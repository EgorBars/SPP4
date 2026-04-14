using InventoryControlSystem;
using OrderProcessingSystem;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TestingEngine;

namespace InventoryTests
{
    [Suite]
    public class WarehouseTests
    {
        private WarehouseManager _service;

        [Startup]
        public void Init() => _service = new WarehouseManager();

        // 1. ИТЕРАТОР: Метод-источник данных (yield return)
        // Это требование по "механизму генерации тест-кейсов с использованием итераторов"
        public static IEnumerable<object[]> WeightSource()
        {
            yield return new object[] { 10, 2.5, 25.0 };
            yield return new object[] { 5, 4.0, 20.0 };
            yield return new object[] { 1, 100.0, 100.0 };
        }

        [Case("Тест веса через yield return")]
        [CaseSource(nameof(WeightSource))] // Указываем имя итератора
        [Category("Calculation")]
        [Priority(1)]
        public void WeightTestWithSource(int q, double w, double exp)
        {
            _service.ClearInventory();
            _service.RegisterItem(new Product
            {
                Id = 1,
                Name = "IteratedProduct",
                Quantity = q,
                WeightPerUnit = (decimal)w
            });

            // Используем дерево выражений для проверки
            double actualWeight = _service.GetTotalWeight();
            Verify.That(() => actualWeight == exp);
        }

        // 2. ДЕРЕВЬЯ ВЫРАЖЕНИЙ: Демонстрация детального разбора ошибки
        [Case("Демонстрация дерева выражений (Провал)")]
        [Category("Demo")]
        [Priority(3)]
        public void ExpressionTreeDemo()
        {
            _service.RegisterItem(new Product { Id = 10, Name = "Apple", WeightPerUnit = 1.5m });
            int count = _service.TotalTypes;

            // Если этот тест упадет, Assertions.cs выведет: 
            // "Левая часть: 1, Оператор: Equal, Правая часть: 99"
            Verify.That(() => count == 99);
        }

        [Case("Демонстрация дерева выражений (Провал)")]
        [Priority(1)]
        public void ExpressionTree()
        {
            _service.RegisterItem(new Product { Id = 10, Name = "Apple", WeightPerUnit = 1.5m });
            int count = _service.TotalTypes;

            // Если этот тест упадет, Assertions.cs выведет: 
            // "Левая часть: 1, Оператор: Equal, Правая часть: 99"
            Verify.That(() => count == 77);
        }

        [Case("Поиск по ID")]
        [CaseData(1)]
        [Category("Search")]
        public void SearchByIdTest(int id)
        {
            _service.RegisterItem(new Product
            {
                Id = id,
                Name = "Product" + id,
                Quantity = 1,
                WeightPerUnit = 1.0m
            });

            var result = _service.FindById(id);
            Verify.That(() => result != null);
        }

        [Case("Проверка типа и названия")]
        [Category("Smoke")]
        [Priority(2)]
        public void FieldsTest()
        {
            var i = new Product
            {
                Id = 777,
                Name = "Gold Product",
                Quantity = 7,
                WeightPerUnit = 0.5m
            };

            Verify.That(() => i.Name.Contains("Gold"));
            Verify.IsType<Product>(i);
        }

        [Case("Ошибка: пустой Name")]
        [Category("Negative")]
        public void ErrorNameTest() =>
            Verify.ExpectException<ArgumentException>(() =>
                _service.RegisterItem(new Product
                {
                    Id = 1,
                    Name = "",
                    Quantity = 1,
                    WeightPerUnit = 1.0m
                }));

        [Case("Удаление товара")]
        [Category("Search")]
        public void RemoveTest()
        {
            _service.RegisterItem(new Product
            {
                Id = 100,
                Name = "Delete Me",
                Quantity = 1,
                WeightPerUnit = 1.0m
            });
            _service.RemoveItem(100);
            int total = _service.TotalTypes;
            Verify.That(() => total == 0);
        }

        [Case("Асинхронная синхронизация")]
        [Category("Cloud")]
        public async Task SyncTest()
        {
            _service.RegisterItem(new Product { Id = 300, Name = "Sync", Quantity = 1, WeightPerUnit = 1.0m });
            int cloudCount = await _service.SyncWithCloudAsync();
            Verify.That(() => cloudCount > 0);
        }

        [Case("Тест с тайм-аутом")]
        [Timeout(500)]
        [Category("Performance")]
        public async Task TimeoutFailTest()
        {
            await Task.Delay(200); // Пройдет, так как < 500
            Verify.ThatTrue(true);
        }

        [Case("Пропущенный тест")]
        [Skip]
        public void Skipped() { }

        [Cleanup]
        public void End() => _service = null;
    }
}