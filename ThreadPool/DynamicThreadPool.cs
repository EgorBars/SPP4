using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ThreadPool
{
    public class PoolEventArgs : EventArgs
    {
        public string Message { get; }
        public ConsoleColor Color { get; }
        public int ActiveThreads { get; }
        public int QueueSize { get; }

        public PoolEventArgs(string message, ConsoleColor color, int activeThreads, int queueSize)
        {
            Message = message;
            Color = color;
            ActiveThreads = activeThreads;
            QueueSize = queueSize;
        }
    }

    public class DynamicThreadPool : IDisposable
    {
        private readonly int _minThreads;
        private readonly int _maxThreads;
        private readonly TimeSpan _threadIdleTimeout;
        private readonly TimeSpan _queueWaitTimeout;
        private readonly TimeSpan _taskMaxDuration;

        private int _queueSize;
        private int _activeThreads;
        private int _workingThreads;
        private bool _disposed;
        private DateTime _lastLogTime;

        private readonly BlockingCollection<ICustomTask> _taskQueue;
        private readonly List<PoolThread> _threads;
        private readonly object _threadLock = new object();
        private readonly CancellationTokenSource _cts;

        // 1. Событие для логирования и изменения статуса пула
        public event EventHandler<PoolEventArgs> PoolNotification;
        // 2. События жизненного цикла задач
        public event EventHandler<ICustomTask> TaskStarted;
        public event EventHandler<ICustomTask> TaskCompleted;

        public DynamicThreadPool(
            int minThreads = 2,
            int maxThreads = 10,
            int threadIdleTimeoutSeconds = 5,
            int queueWaitTimeoutMilliseconds = 500,
            int taskMaxDurationSeconds = 7)
        {
            _minThreads = minThreads;
            _maxThreads = maxThreads;
            _threadIdleTimeout = TimeSpan.FromSeconds(threadIdleTimeoutSeconds);
            _queueWaitTimeout = TimeSpan.FromMilliseconds(queueWaitTimeoutMilliseconds);
            _taskMaxDuration = TimeSpan.FromSeconds(taskMaxDurationSeconds);

            _taskQueue = new BlockingCollection<ICustomTask>(new ConcurrentQueue<ICustomTask>());
            _threads = new List<PoolThread>();
            _cts = new CancellationTokenSource();
            _lastLogTime = DateTime.Now;

            for (int i = 0; i < _minThreads; i++)
            {
                CreateThread();
            }

            Task.Run(ScalingMonitor);
        }

        private void CreateThread()
        {
            lock (_threadLock)
            {
                if (_threads.Count >= _maxThreads)
                    return;

                var thread = new PoolThread(
                    _taskQueue,
                    _cts.Token,
                    _threadIdleTimeout,
                    _queueWaitTimeout,
                    RemoveThread,
                    OnThreadWorkStart,
                    OnThreadWorkEnd,
                    () => Interlocked.Decrement(ref _queueSize),
                    RaiseNotification 
                );

                _threads.Add(thread);
                thread.Start();
                _activeThreads++;

                RaiseNotification($"Создан поток #{thread.Id}, всего потоков: {_threads.Count}", ConsoleColor.Green);
            }
        }

        private void RemoveThread(PoolThread thread)
        {
            lock (_threadLock)
            {
                if (_threads.Remove(thread))
                {
                    _activeThreads--;
                    RaiseNotification($"Удален поток #{thread.Id}, осталось потоков: {_threads.Count}", ConsoleColor.Yellow);
                }
            }
        }

        private async Task ScalingMonitor()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                await Task.Delay(500);

                var now = DateTime.Now;
                var currentQueueSize = _queueSize;

                lock (_threadLock)
                {
                    // Проверка зависших потоков
                    for (int i = _threads.Count - 1; i >= 0; i--)
                    {
                        var t = _threads[i];
                        if (t.IsWorking && t.TaskStartTime.HasValue &&
                            (now - t.TaskStartTime.Value) > _taskMaxDuration)
                        {
                            RaiseNotification($"ОБНАРУЖЕН ЗАВИСШИЙ ПОТОК #{t.Id}! Замена...", ConsoleColor.Red);

                            t.Abandon();
                            _threads.RemoveAt(i);
                            _activeThreads--;
                            Interlocked.Decrement(ref _workingThreads);

                            CreateThread();
                        }
                    }

                    // Масштабирование вверх
                    var currentThreads = _threads.Count;
                    if (currentQueueSize > currentThreads * 2 && currentThreads < _maxThreads)
                    {
                        int threadsToAdd = Math.Min(_maxThreads - currentThreads, currentQueueSize - currentThreads);
                        for (int i = 0; i < threadsToAdd; i++) CreateThread();
                        RaiseNotification($"Масштабирование вверх: добавлено {threadsToAdd} потоков.", ConsoleColor.Cyan);
                    }
                }

                // Периодический статус
                if (DateTime.Now - _lastLogTime > TimeSpan.FromSeconds(5))
                {
                    RaiseNotification($"Статус: Потоков: {_threads.Count}, Работают: {_workingThreads}, Очередь: {currentQueueSize}", ConsoleColor.Gray);
                    _lastLogTime = DateTime.Now;
                }
            }
        }

        public void EnqueueTask(ICustomTask task)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(DynamicThreadPool));

            Interlocked.Increment(ref _queueSize);
            RaiseNotification($"Добавлена задача: {task.Name}, размер очереди: {_queueSize}", ConsoleColor.Blue);
            _taskQueue.Add(task);
        }

        public async Task WaitForCompletionAsync()
        {
            while (_queueSize > 0 || _workingThreads > 0)
            {
                await Task.Delay(100);
            }
        }

        // Вспомогательные методы для вызова событий
        private void RaiseNotification(string message, ConsoleColor color)
        {
            PoolNotification?.Invoke(this, new PoolEventArgs(message, color, _activeThreads, _queueSize));
        }

        private void OnThreadWorkStart(ICustomTask task)
        {
            Interlocked.Increment(ref _workingThreads);
            TaskStarted?.Invoke(this, task);
        }

        private void OnThreadWorkEnd(ICustomTask task)
        {
            Interlocked.Decrement(ref _workingThreads);
            TaskCompleted?.Invoke(this, task);
        }

        public void Dispose()
        {
            if (_disposed) return;

            _cts.Cancel();
            _taskQueue.CompleteAdding();

            List<PoolThread> threadsToJoin;
            lock (_threadLock)
            {
                threadsToJoin = new List<PoolThread>(_threads);
            }

            foreach (var thread in threadsToJoin)
            {
                thread.Join(TimeSpan.FromSeconds(1));
            }

            _cts.Dispose();
            _taskQueue.Dispose();
            _disposed = true;
        }
    }

    public class PoolThread
    {
        public int Id { get; private set; }
        public bool IsWorking { get; private set; }
        public DateTime? TaskStartTime { get; private set; }

        private readonly BlockingCollection<ICustomTask> _taskQueue;
        private readonly CancellationToken _cancellationToken;
        private readonly TimeSpan _idleTimeout;
        private readonly TimeSpan _queueWaitTimeout;
        private readonly Thread _thread;

        private readonly Action<PoolThread> _onThreadExit;
        private readonly Action<ICustomTask> _onWorkStart;
        private readonly Action<ICustomTask> _onWorkEnd;
        private readonly Action _onTaskTaken;
        private readonly Action<string, ConsoleColor> _logger;

        private DateTime _lastActivity;
        private bool _isAbandoned = false;

        public PoolThread(
            BlockingCollection<ICustomTask> taskQueue,
            CancellationToken cancellationToken,
            TimeSpan idleTimeout,
            TimeSpan queueWaitTimeout,
            Action<PoolThread> onThreadExit,
            Action<ICustomTask> onWorkStart,
            Action<ICustomTask> onWorkEnd,
            Action onTaskTaken,
            Action<string, ConsoleColor> logger)
        {
            _taskQueue = taskQueue;
            _cancellationToken = cancellationToken;
            _idleTimeout = idleTimeout;
            _queueWaitTimeout = queueWaitTimeout;
            _onThreadExit = onThreadExit;
            _onWorkStart = onWorkStart;
            _onWorkEnd = onWorkEnd;
            _onTaskTaken = onTaskTaken;
            _logger = logger;

            _thread = new Thread(ExecuteLoop) { IsBackground = true };
            _lastActivity = DateTime.Now;
        }

        public void Abandon() => _isAbandoned = true;

        public void Start()
        {
            _thread.Start();
            Id = _thread.ManagedThreadId;
        }

        private async void ExecuteLoop()
        {
            while (!_cancellationToken.IsCancellationRequested && !_isAbandoned)
            {
                try
                {
                    if (_taskQueue.TryTake(out var task, (int)_queueWaitTimeout.TotalMilliseconds, _cancellationToken))
                    {
                        _onTaskTaken?.Invoke();

                        IsWorking = true;
                        TaskStartTime = DateTime.Now;
                        _onWorkStart?.Invoke(task);

                        _logger?.Invoke($"Поток #{Id} выполняет задачу: {task.Name}", ConsoleColor.Yellow);

                        try
                        {
                            await task.ExecuteAsync();
                        }
                        catch (Exception ex)
                        {
                            _logger?.Invoke($"Ошибка при выполнении {task.Name} в потоке #{Id}: {ex.Message}", ConsoleColor.DarkRed);
                        }

                        _onWorkEnd?.Invoke(task);
                        IsWorking = false;
                        TaskStartTime = null;
                        _lastActivity = DateTime.Now;
                    }
                    else
                    {
                        if (DateTime.Now - _lastActivity > _idleTimeout)
                        {
                            _logger?.Invoke($"Поток #{Id} завершается из-за простоя", ConsoleColor.Gray);
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger?.Invoke($"Ошибка в цикле потока #{Id}: {ex.Message}", ConsoleColor.DarkRed);
                }
            }

            if (!_isAbandoned)
                _onThreadExit?.Invoke(this);
        }

        public void Join(TimeSpan timeout) => _thread.Join(timeout);
    }
}