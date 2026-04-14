using System;
using System.Linq.Expressions;

namespace TestingEngine
{
    public static class Verify
    {
        public static void That(Expression<Func<bool>> expression)
        {
            var func = expression.Compile();
            if (func()) return; 

            string detailedMessage = "Провал проверки выражения!";

            if (expression.Body is BinaryExpression binary)
            {
                try
                {
                    var leftValue = Expression.Lambda(binary.Left).Compile().DynamicInvoke();
                    var rightValue = Expression.Lambda(binary.Right).Compile().DynamicInvoke();
                    var op = binary.NodeType; 

                    detailedMessage = $"\n[!] СБОЙ: {expression.Body}\n" +
                                      $"    Причина: Выражение ложно\n" +
                                      $"    Левая часть:  {leftValue}\n" +
                                      $"    Оператор:    {op}\n" +
                                      $"    Правая часть: {rightValue}";
                }
                catch
                {
                    detailedMessage = $"[!] СБОЙ выражения: {expression.Body}";
                }
            }
            else
            {
                detailedMessage = $"[!] СБОЙ: Условие ({expression.Body}) не выполнено.";
            }

            throw new EngineException(detailedMessage);
        }


        public static void ThatEqual(object exp, object act)
        {
            if (!Equals(exp, act)) throw new EngineException($"Ждали {exp}, получили {act}");
        }

        public static void NotEqual(object v1, object v2)
        {
            if (Equals(v1, v2)) throw new EngineException($"Значения {v1} и {v2} равны, а не должны");
        }

        public static void ThatTrue(bool cond)
        {
            if (!cond) throw new EngineException("Условие ложно");
        }

        public static void ThatFalse(bool cond)
        {
            if (cond) throw new EngineException("Условие истинно");
        }

        public static void NotNull(object o)
        {
            if (o == null) throw new EngineException("Объект равен null");
        }

        public static void IsNull(object o)
        {
            if (o != null) throw new EngineException("Объект не равен null");
        }

        public static void GreaterThan(double v, double lim)
        {
            if (v <= lim) throw new EngineException($"{v} не больше {lim}");
        }

        public static void ContainsText(string p, string f)
        {
            if (f == null || !f.Contains(p)) throw new EngineException($"Текст '{f}' не содержит '{p}'");
        }

        public static void IsType<T>(object o)
        {
            if (!(o is T)) throw new EngineException($"Тип {o?.GetType().Name} не совпадает с {typeof(T).Name}");
        }

        public static void ExpectException<T>(Action a) where T : Exception
        {
            try { a(); }
            catch (T) { return; }
            catch (Exception e) { throw new EngineException($"Ждали {typeof(T).Name}, вылетело {e.GetType().Name}"); }
            throw new EngineException($"Исключение {typeof(T).Name} не вызвано");
        }
    }
}