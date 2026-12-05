using System.Net.Http;             // Подключает HttpClient для отправки HTTP-запросов
using System.Net.Http.Json;        // Подключает удобный метод GetFromJsonAsync для автоматического превращения JSON в C#-объекты
using CurrencyConverter.Models;    // Подключает модели данных (CbrResponse и CurrencyItem)

namespace CurrencyConverter.Services; // Пространство имён для сервисов клиента

// Интерфейс контракта: описывает, что должен уметь любой сервис курсов валют.
// Нужен для тестов, чтобы подменять реальный запрос в сеть на FakeCurrencyService (мок).
public interface ICurrencyService
{
    Task<(List<CurrencyItem> Currencies, DateTime ActualDate)> GetCurrenciesForDateAsync(DateTime targetDate);
}

public class CurrencyService : ICurrencyService // Реализация интерфейса, которая ходит в реальный сервер
{
    private readonly HttpClient _httpClient; // Поле для хранения HTTP-клиента

    public CurrencyService(HttpClient? httpClient = null) // Конструктор (принимает готовый HttpClient или создаёт свой)
    {
        if (httpClient != null)
        {
            _httpClient = httpClient; // Если HttpClient передали извне, используем его
        }
        else
        {
            var handler = new HttpClientHandler { UseProxy = false }; // Отключаем системный прокси Windows, чтобы запросы к 127.0.0.1 шли напрямую и не блокировались
            _httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("http" + "://127.0.0.1:5055/"), // Базовый адрес вашего локального сервера
                Timeout = TimeSpan.FromSeconds(3) // Ограничение ожидания ответа — 3 секунды, чтобы программа не зависала надолго при выключенном сервере
            };
        }
    }

    // Главный метод получения курсов: принимает желаемую дату, возвращает список валют и фактическую дату найденного курса
    public async Task<(List<CurrencyItem> Currencies, DateTime ActualDate)> GetCurrenciesForDateAsync(DateTime targetDate)
    {
        DateTime currentDate = targetDate.Date; // Отбрасываем время (часы/минуты), оставляем только дату
        string lastError = "Неизвестная ошибка"; // Переменная для запоминания текста ошибки, если все попытки провалятся

        for (int i = 0; i < 7; i++) // Цикл отката назад: пробуем найти курс максимум на 7 дней вглубь (на случай длинных праздников)
        {
            string url = $"api/rates/{currentDate:yyyy-MM-dd}"; // Формируем хвост адреса, например: "api/rates/2026-11-25"
            try
            {
                // Отправляем GET-запрос на сервер и сразу десериализуем полученный JSON в объект CbrResponse
                var response = await _httpClient.GetFromJsonAsync<CbrResponse>(url);

                // Проверяем, что ответ пришёл и список валют в нём не пустой
                if (response != null && response.Valute.Any())
                {
                    var list = response.Valute.Values.ToList(); // Превращаем словарь валют из JSON в обычный список

                    // В файле ЦБ РФ нет самого российского рубля (все курсы даны относительно него),
                    // поэтому вручную добавляем RUB с курсом 1 к 1, чтобы можно было конвертировать из рублей и в рубли
                    list.Insert(0, new CurrencyItem
                    {
                        CharCode = "RUB",
                        Name = "Российский рубль",
                        Nominal = 1,
                        Value = 1m
                    });

                    // Сортируем список: рубль ставим самым первым (0), остальные валюты (1) — по алфавиту по названию.
                    // Возвращаем готовый список и currentDate (ту дату, за которую реально нашлись курсы).
                    return (list.OrderBy(c => c.CharCode == "RUB" ? 0 : 1).ThenBy(c => c.Name).ToList(), currentDate);
                }
            }
            catch (Exception ex) // Если сервер вернул 404 (нет курса за выходной) или выключен
            {
                // Запоминаем адрес и текст ошибки на случай, если за все 7 дней ничего не найдём
                lastError = $"{_httpClient.BaseAddress}{url} -> {ex.Message}";
            }

            currentDate = currentDate.AddDays(-1); // Сдвигаем дату на 1 день назад и повторяем цикл
        }

        throw new Exception(lastError); // Если за 7 дней назад курс так и не нашёлся (например, сервер вообще не запущен), выбрасываем исключение с последней ошибкой
    }
}
