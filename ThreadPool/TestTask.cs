using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Linq;
using TestingEngine;

namespace ThreadPool
{
    public class TestTask : ICustomTask
    {
        public string Name { get; }
        private readonly Type _type;
        private readonly MethodInfo _method;
        private readonly object[] _args;

        public TestTask(Type type, MethodInfo method, object[] args)
        {
            _type = type;
            _method = method;
            _args = args;

            string argsStr = args != null ? string.Join(", ", args) : "";
            Name = $"{method.Name}({argsStr})";
        }

        public async Task ExecuteAsync()
        {
            var instance = Activator.CreateInstance(_type);

            var startup = _type.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<StartupAttribute>() != null);
            var cleanup = _type.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<CleanupAttribute>() != null);

            try
            {
                // 1. Выполняем Setup ([Startup])
                startup?.Invoke(instance, null);

                // 2. Подготавливаем аргументы
                var parameters = _method.GetParameters();
                object[] convertedArgs = null;
                if (_args != null && parameters.Length > 0)
                {
                    convertedArgs = new object[parameters.Length];
                    for (int i = 0; i < parameters.Length; i++)
                    {
                        convertedArgs[i] = Convert.ChangeType(_args[i], parameters[i].ParameterType);
                    }
                }

                // 3. Вызываем сам тест
                var result = _method.Invoke(instance, convertedArgs);

                // Если метод асинхронный (возвращает Task), дожидаемся его
                if (result is Task task)
                {
                    await task;
                }
            }
            catch (TargetInvocationException ex)
            {

                throw ex.InnerException ?? ex;
            }
            finally
            {
                // 4. Выполняем Teardown ([Cleanup])
                cleanup?.Invoke(instance, null);
            }
        }
    }
}