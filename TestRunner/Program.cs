using ThreadPool;
using InventoryTests;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using TestingEngine;

class Program
{
    private static readonly object _consoleLock = new object();

    static async Task Main()
    {
        Console.WriteLine(">>> ENGINE V5.0 (LAB 4: EVENTS, ITERATORS & EXPRESSIONS) <<<\n");

        var assembly = typeof(WarehouseTests).Assembly;

        // 1. ФИЛЬТРАЦИЯ ТЕСТОВ (ДЕЛЕГАТЫ) 
        Func<MethodInfo, bool> testFilter = method =>
        {
            var category = method.GetCustomAttribute<CategoryAttribute>();
            var skip = method.GetCustomAttribute<SkipAttribute>();

            // Фильтр: не пропускать Skip и категорию Demo
            return skip == null && (category == null || category.Name != "Demo");
        };

       
        var discoveredMethods = assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<SuiteAttribute>() != null)
            .SelectMany(t => t.GetMethods()
                .Where(m => m.GetCustomAttribute<CaseAttribute>() != null)
                .Where(testFilter)
                .Select(m => new {
                    Type = t,
                    Method = m,
                    Prio = m.GetCustomAttribute<PriorityAttribute>()?.Level ?? 999
                }))
            .OrderBy(m => m.Prio) // Сортируем: 1, 2, 3...
            .ToList();
        //2. ПОДПИСКА НА СОБЫТИЯ ПУЛА 
        using (var threadPool = new DynamicThreadPool(minThreads: 3, maxThreads: 10))
        {
            // Подписка на системные уведомления пула
            threadPool.PoolNotification += (sender, e) =>
            {
                lock (_consoleLock)
                {
                    Console.ForegroundColor = e.Color;
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [POOL_EVENT] {e.Message} (Threads: {e.ActiveThreads})");
                    Console.ResetColor();
                }
            };

            // Подписка на начало/конец задачи
            threadPool.TaskStarted += (sender, task) => { /* Можно логировать начало */ };
            threadPool.TaskCompleted += (sender, task) => { /* Можно логировать конец */ };

            Console.WriteLine($"--- Подготовлено методов после фильтрации: {discoveredMethods.Count} ---\n");

            // 3. ГЕНЕРАЦИЯ ТЕСТОВ (ИТЕРАТОРЫ) 
            var allTasks = PrepareTasksWithIterators(discoveredMethods);

            var stopwatch = Stopwatch.StartNew();

            foreach (var task in allTasks)
            {
                threadPool.EnqueueTask(task);
            }

            Console.WriteLine($"\nВсего задач в очереди: {allTasks.Count}. Ожидаем завершения...\n");
            await threadPool.WaitForCompletionAsync();

            stopwatch.Stop();
            Console.WriteLine($"\n=== ТЕСТИРОВАНИЕ ЗАВЕРШЕНО ===");
            Console.WriteLine($"Время выполнения: {stopwatch.ElapsedMilliseconds}ms");
        }

        // Демонстрация отказоустойчивости (опционально)
        await DemonstrateFaultTolerance();
    }

    /// Механизм генерации тест-кейсов. 
    /// Обрабатывает обычные параметры [CaseData] и итераторы [CaseSource] (yield return).
    private static List<ICustomTask> PrepareTasksWithIterators(IEnumerable<dynamic> tests)
    {
        var tasks = new List<ICustomTask>();

        foreach (var test in tests)
        {
            MethodInfo method = test.Method;
            Type type = test.Type;

            // А) Проверяем наличие [CaseSource] (yield return)
            var sourceAttr = method.GetCustomAttribute<CaseSourceAttribute>();
            if (sourceAttr != null)
            {
                // Ищем метод-источник в том же классе
                var sourceMethod = type.GetMethod(sourceAttr.SourceName, BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic);
                if (sourceMethod != null)
                {
                    // Вызываем итератор и получаем данные
                    var dataItems = sourceMethod.Invoke(null, null) as IEnumerable<object[]>;
                    if (dataItems != null)
                    {
                        foreach (var args in dataItems)
                        {
                            tasks.Add(new TestTask(type, method, args));
                        }
                        continue; // Переходим к следующему тесту
                    }
                }
            }

            // Б) Проверяем наличие [CaseData] (простые параметры)
            var dataAttributes = method.GetCustomAttributes<CaseDataAttribute>().ToList();
            if (dataAttributes.Any())
            {
                foreach (var attr in dataAttributes)
                {
                    tasks.Add(new TestTask(type, method, attr.Args));
                }
            }
            else if (sourceAttr == null)
            {
                // В) Обычный тест без параметров
                tasks.Add(new TestTask(type, method, null));
            }
        }

        return tasks;
    }

    private static async Task DemonstrateFaultTolerance()
    {
        Console.WriteLine("\n=== Демонстрация отказоустойчивости (Events Edition) ===");

        using (var threadPool = new DynamicThreadPool(minThreads: 2, maxThreads: 2))
        {
            threadPool.PoolNotification += (s, e) => Console.WriteLine($"   > {e.Message}");

            threadPool.EnqueueTask(new FaultyTestTask());
            threadPool.EnqueueTask(new SimpleTestTask("SafeTask_1"));

            await Task.Delay(2000);
            await threadPool.WaitForCompletionAsync();
        }
    }
}

public class FaultyTestTask : ICustomTask
{
    public string Name => "FaultyTask (Critical Error)";
    public async Task ExecuteAsync()
    {
        await Task.Delay(100);
        throw new Exception("Критический сбой в логике задачи!");
    }
}

public class SimpleTestTask : ICustomTask
{
    public string Name { get; }
    public SimpleTestTask(string name) => Name = name;
    public async Task ExecuteAsync() => await Task.Delay(300);
}