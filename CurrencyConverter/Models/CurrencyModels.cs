using System.Text.Json.Serialization;

namespace CurrencyConverter.Models;

public class CbrResponse
{
    [JsonPropertyName("Date")]
    public DateTime Date { get; set; }

    [JsonPropertyName("Valute")]
    public Dictionary<string, CurrencyItem> Valute { get; set; } = new();
}

public class CurrencyItem
{
    [JsonPropertyName("CharCode")]
    public string CharCode { get; set; } = string.Empty;
        
    [JsonPropertyName("Nominal")]
    public int Nominal { get; set; }

    [JsonPropertyName("Name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("Value")]
    public decimal Value { get; set; }

    public string DisplayName => $"{Name} ({CharCode})";
    public decimal RatePerOne => Value / Nominal;
}
