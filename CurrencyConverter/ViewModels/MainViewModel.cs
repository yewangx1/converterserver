using System.Collections.ObjectModel; // Подключает ObservableCollection — список, который сам уведомляет интерфейс об изменении элементов
using System.IO;                      // Подключает работу с файлами (для сохранения и загрузки настроек)
using System.Text.Json;               // Подключает сериализацию настроек в JSON
using CommunityToolkit.Mvvm.ComponentModel; // Подключает библиотеку MVVM Toolkit (ObservableObject и атрибут [ObservableProperty])
using CurrencyConverter.Models;       // Подключает модели данных (CurrencyItem)
using CurrencyConverter.Services;     // Подключает интерфейс сервиса получения курсов (ICurrencyService)

namespace CurrencyConverter.ViewModels; // Пространство имён для ViewModel

// Наследуемся от ObservableObject, чтобы свойства могли оповещать окно об изменениях.
// Модификатор partial нужен, чтобы MVVM Toolkit мог догенерировать код для [ObservableProperty].
public partial class MainViewModel : ObservableObject
{
    private readonly ICurrencyService _currencyService; // Ссылка на сервис курсов (в программе — CurrencyService, в тестах — FakeCurrencyService)
    private readonly string _stateFilePath;             // Путь к JSON-файлу, куда сохраняются выбранные валюты и дата
    private bool _isUpdating;                           // Флаг-предохранитель от бесконечной рекурсии при двустороннем пересчёте
    private bool _isInitializing = true;                // Флаг первоначальной загрузки, чтобы не запускать лишние запросы при восстановлении настроек

    // Список валют для привязки к выпадающим спискам (ComboBox) в окне
    public ObservableCollection<CurrencyItem> Currencies { get; } = new();

    // Атрибут [ObservableProperty] автоматически превращает приватные поля (_selectedDate и др.)
    // в публичные свойства (SelectedDate и др.) с уведомлением интерфейса (OnPropertyChanged)
    [ObservableProperty] private DateTime _selectedDate = DateTime.Today;      // Выбранная пользователем дата (по умолчанию — сегодня)
    [ObservableProperty] private string _statusHint = "Загрузка курсов...";    // Текст подсказки внизу окна (дата курса или ошибка)
    [ObservableProperty] private CurrencyItem? _leftCurrency;                  // Выбранная левая валюта
    [ObservableProperty] private CurrencyItem? _rightCurrency;                 // Выбранная правая валюта
    [ObservableProperty] private string _leftAmount = "1";                     // Сумма в левом поле ввода
    [ObservableProperty] private string _rightAmount = string.Empty;           // Сумма в правом поле ввода

    // Конструктор принимает сервис курсов и необязательный путь к файлу настроек (в тестах передаётся временный файл)
    public MainViewModel(ICurrencyService currencyService, string? customStatePath = null)
    {
        _currencyService = currencyService;
        _stateFilePath = customStatePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), // Системная папка AppData\Local
            "CurrencyConverterState.json");
    }

    // Метод первичной инициализации при открытии окна
    public async Task InitializeAsync()
    {
        var saved = LoadState(); // Пытаемся прочитать прошлые настройки пользователя с диска
        _isInitializing = true;  // Включаем режим инициализации, чтобы изменение SelectedDate не вызвало преждевременный запрос
        if (saved != null)
        {
            SelectedDate = saved.Date;       // Восстанавливаем прошлую дату
            LeftAmount = saved.LeftAmount;   // Восстанавливаем прошлую сумму
        }
        _isInitializing = false; // Выключаем режим инициализации

        // Загружаем курсы с сервера, передавая коды сохранённых валют (или RUB и USD по умолчанию)
        await LoadDataAsync(saved?.LeftCode ?? "RUB", saved?.RightCode ?? "USD");
    }

    // Метод загрузки курсов валют за выбранную дату
    public async Task LoadDataAsync(string? targetLeftCode = null, string? targetRightCode = null)
    {
        try
        {
            // Запрашиваем список валют и фактическую дату у сервиса
            var (items, actualDate) = await _currencyService.GetCurrenciesForDateAsync(SelectedDate);

            // Если фактическая дата совпала с выбранной — пишем её; если сервис откатился назад — предупреждаем пользователя
            StatusHint = actualDate.Date == SelectedDate.Date
                ? $"Курс на {actualDate:dd MMMM yyyy}"
                : $"На выбранную дату курса нет. Показан курс на {actualDate:dd MMMM yyyy}";

            // Запоминаем, какие валюты были выбраны до обновления списка
            var prevLeft = targetLeftCode ?? LeftCurrency?.CharCode ?? "RUB";
            var prevRight = targetRightCode ?? RightCurrency?.CharCode ?? "USD";

            Currencies.Clear(); // Очищаем старый список валют
            foreach (var item in items) Currencies.Add(item); // Заполняем новыми курсами

            _isUpdating = true; // Блокируем автоматический пересчёт, пока назначаем обе валюты
            // Находим нужные валюты по коду (или берём первую/вторую из списка, если код не найден)
            LeftCurrency = Currencies.FirstOrDefault(c => c.CharCode == prevLeft) ?? Currencies.FirstOrDefault();
            RightCurrency = Currencies.FirstOrDefault(c => c.CharCode == prevRight) ?? Currencies.Skip(1).FirstOrDefault();
            _isUpdating = false; // Снимаем блокировку

            ConvertLeftToRight(); // Пересчитываем правое поле по новому курсу
            SaveState();          // Сохраняем выбор пользователя на диск
        }
        catch (Exception ex)
        {
            StatusHint = ex.Message; // Если сервер недоступен или произошла ошибка — выводим её текст в подсказку
        }
    }

    // Автоматические обработчики от MVVM Toolkit: срабатывают сразу при изменении соответствующего свойства
    partial void OnSelectedDateChanged(DateTime value)
    {
        if (!_isInitializing) _ = LoadDataAsync(); // При выборе новой даты в календаре заново грузим курсы
    }

    partial void OnLeftCurrencyChanged(CurrencyItem? value) { ConvertLeftToRight(); SaveState(); }  // Сменили левую валюту -> пересчёт вправо
    partial void OnRightCurrencyChanged(CurrencyItem? value) { ConvertLeftToRight(); SaveState(); } // Сменили правую валюту -> пересчёт вправо
    partial void OnLeftAmountChanged(string value) { ConvertLeftToRight(); SaveState(); }           // Ввели число слева -> пересчёт вправо
    partial void OnRightAmountChanged(string value) { ConvertRightToLeft(); SaveState(); }          // Ввели число справа -> пересчёт влево

    // Пересчёт из левого поля в правое
    private void ConvertLeftToRight()
    {
        if (_isUpdating || LeftCurrency == null || RightCurrency == null) return; // Защита от цикла и пустых валют
        _isUpdating = true; // Ставим флаг, чтобы изменение RightAmount не запустило ConvertRightToLeft()

        // Заменяем точку на запятую, чтобы корректно парсить числа в русской локали ("1.5" и "1,5")
        if (decimal.TryParse(LeftAmount.Replace('.', ','), out decimal amount))
        {
            // Кросс-курс через рубль: переводим сумму в рубли (умножаем на курс за 1 ед.) и делим на курс целевой валюты
            decimal result = (amount * LeftCurrency.RatePerOne) / RightCurrency.RatePerOne;
            RightAmount = Math.Round(result, 2).ToString(); // Округляем до 2 знаков после запятой (до копеек/центов)
        }
        else RightAmount = string.Empty; // Если ввели буквы или очистили поле — очищаем соседнее поле

        _isUpdating = false; // Снимаем блокировку
    }

    // Обратный пересчёт: из правого поля в левое
    private void ConvertRightToLeft()
    {
        if (_isUpdating || LeftCurrency == null || RightCurrency == null) return;
        _isUpdating = true;

        if (decimal.TryParse(RightAmount.Replace('.', ','), out decimal amount))
        {
            decimal result = (amount * RightCurrency.RatePerOne) / LeftCurrency.RatePerOne;
            LeftAmount = Math.Round(result, 2).ToString();
        }
        else LeftAmount = string.Empty;

        _isUpdating = false;
    }

    // Сохранение текущего состояния (дата, коды валют, сумма) в JSON-файл
    private void SaveState()
    {
        if (_isInitializing || LeftCurrency == null || RightCurrency == null) return;
        try
        {
            var state = new SavedState(SelectedDate, LeftCurrency.CharCode, RightCurrency.CharCode, LeftAmount);
            File.WriteAllText(_stateFilePath, JsonSerializer.Serialize(state));
        }
        catch { } // Игнорируем ошибки записи (например, если файл занят)
    }

    // Загрузка сохранённого состояния при запуске программы
    private SavedState? LoadState()
    {
        try
        {
            if (File.Exists(_stateFilePath))
                return JsonSerializer.Deserialize<SavedState>(File.ReadAllText(_stateFilePath));
        }
        catch { }
        return null;
    }

    // Компактная неизменяемая структура (record) для удобной упаковки настроек в JSON
    private record SavedState(DateTime Date, string LeftCode, string RightCode, string LeftAmount);
}
