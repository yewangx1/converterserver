using System.Collections.Concurrent;
using System.Net;
using System.Text;

var cache = new ConcurrentDictionary<string, string>(); //// Создаёт словарь в памяти: ключ — дата, значение — JSON-ответ
using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)"); // // Притворяется обычным браузером, чтобы сайт ЦБ не отклонил запрос

string prefix = "http" + "://127.0.0.1:5055/";
using var listener = new HttpListener();
listener.Prefixes.Add(prefix);
listener.Start();
Console.WriteLine("Сервер запущен на " + prefix);

while (true)
{
    var context = await listener.GetContextAsync(); // Асинхронно ждёт, пока клиент (WPF-приложение или браузер) сделает запрос
    _ = Task.Run(async () => // Запускает обработку запроса в отдельном фоновом потоке, чтобы не тормозить очередь других запросов
    {
        try //блок перехвата ошибок например интернет
        {
            string dateStr = context.Request.Url!.AbsolutePath.Split('/').Last(); // Берёт путь из URL (например, "/api/rates/2026-11-25"), делит по '/' и забирает последний кусок ("2026-11-25")
            if (!DateTime.TryParse(dateStr, out DateTime date)) // Пытается превратить эту строку в настоящую дату
            {
                context.Response.StatusCode = 400;
                context.Response.Close();
                return;
            }

            string cacheKey = date.ToString("yyyy-MM-dd"); // Приводит дату к единому формату "2026-11-25" — это будет ключ в словаре кэша
            if (!cache.TryGetValue(cacheKey, out string? json)) // Проверяет, есть ли уже сохранённый JSON за эту дату в кэше
            {
                string host = "https" + "://www.cbr-xml-daily.ru"; // Адрес внешнего источника курсов валют
                string cbrUrl = date.Date >= DateTime.Today        // Проверяет: запрошена сегодняшняя/будущая дата или прошедшая?
                    ? $"{host}/daily_json.js"                      // Если сегодня/будущее — берёт актуальный файл на сегодня
                    : $"{host}/archive/{date:yyyy}/{date:MM}/{date:dd}/daily_json.js"; // Если прошлое — формирует ссылку в архив ЦБ за нужный год, месяц и день

                Console.WriteLine($"[ЗАПРОС] {cbrUrl}");
                var response = await httpClient.GetAsync(cbrUrl); // Отправляет GET-запрос на сайт ЦБ и ждёт ответа
                string body = await response.Content.ReadAsStringAsync(); // Считывает тело ответа в виде текста

                if (!response.IsSuccessStatusCode || !body.TrimStart().StartsWith("{")) //Если сайт вернул ошибку или не прислал JSON
                {
                    Console.WriteLine($"[404] Нет данных за {cacheKey}");
                    context.Response.StatusCode = 404;
                    context.Response.Close();
                    return;
                }

                json = body;                                       // Сохраняет полученный текст в переменную json
                cache[cacheKey] = json;                            // Записывает данные в оперативную память (кэширует по ключу даты)
                Console.WriteLine($"[СЕТЬ] Загружен и закэширован курс за {cacheKey}");
            }
            else //если дата уже была найдена в словаре cache
            {
                Console.WriteLine($"[КЭШ] Выдан курс за {cacheKey}");
            }

            byte[] buffer = Encoding.UTF8.GetBytes(json); // Превращает JSON-строку в массив байтов в кодировке UTF-8 для передачи по сети
            context.Response.ContentType = "application/json; charset=utf-8"; // Сообщает клиенту в заголовке, что передаётся именно JSON в UTF-8
            context.Response.ContentLength64 = buffer.Length; // Указывает точный размер передаваемых данных в байтах
            await context.Response.OutputStream.WriteAsync(buffer); // Записывает байты в выходной поток (отправляет данные клиенту)
            context.Response.Close(); // Завершает отправку и закрывает соединение
        }
        catch (Exception ex) //перехватываем ошибки по типу отсут. интернета при запросе ЦБ
        {
            Console.WriteLine($"[ОШИБКА] {ex.Message}");
            context.Response.StatusCode = 500;
            context.Response.Close();
        }
    });
}
