using CurrencyConverter.Models;
using CurrencyConverter.Services;
using CurrencyConverter.ViewModels;
using Xunit;

namespace CurrencyConverter.Tests;
/// Модульные (unit) тесты для проверки бизнес-логики MainViewModel в изоляции от реального сервера.
public class MainViewModelTests
{
    /// Тестовая заглушка (мок), имитирующая работу сервиса получения курсов валют без обращения к сети.
    private class FakeCurrencyService : ICurrencyService
    {
        public Task<(List<CurrencyItem> Currencies, DateTime ActualDate)> GetCurrenciesForDateAsync(DateTime targetDate)
        {
            // Возвращаем фиксированный набор валют с предсказуемыми курсами для точной проверки расчётов

            var list = new List<CurrencyItem>
            {
                new() { CharCode = "RUB", Name = "Российский рубль", Nominal = 1, Value = 1m },
                new() { CharCode = "USD", Name = "Доллар США", Nominal = 1, Value = 100m },
                new() { CharCode = "BGN", Name = "Болгарский лев", Nominal = 1, Value = 50m }
            };
            return Task.FromResult((list, targetDate.AddDays(-1)));
        }
    }

    /// Проверяет корректность двусторонней конвертации при вводе суммы как в левое, так и в правое поле.
    [Fact]
    public async Task Conversion_CalculatesCorrectly_InBothDirections()
    {
        // Создаём уникальный временный путь для файла состояния, чтобы тест не затрагивал реальные настройки программы
        string tempState = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        var vm = new MainViewModel(new FakeCurrencyService(), tempState);

        await vm.LoadDataAsync("USD", "RUB");

        vm.LeftAmount = "2";
        Assert.Equal("200", vm.RightAmount);

        vm.RightAmount = "500";
        Assert.Equal("5", vm.LeftAmount);
    }

    [Fact]
    public async Task StatusHint_ShowsPreviousDate_WhenTargetDateMissing()
    {
        string tempState = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        var vm = new MainViewModel(new FakeCurrencyService(), tempState);
        // Запрашиваем курс за 18 октября (мок вернёт данные за 17 октября)
        vm.SelectedDate = new DateTime(2020, 10, 18);
        await vm.LoadDataAsync();
        // Убеждаемся, что в подсказке для пользователя указано 17-е число  
        Assert.Contains("17", vm.StatusHint);
    }
}
