using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using StockMarket.Web.Models.Alerts;

namespace StockMarket.Web.Extensions;

public static class TempDataAlertExtensions
{
    private const string Key = "Alerts";

    public static void AddAlert(
        this ITempDataDictionary tempData,
        AlertLevel level,
        string text)
    {
        var alerts = Read(tempData.Peek(Key));
        alerts.Add(new AlertMessage(level, text));
        tempData[Key] = JsonSerializer.Serialize(alerts);
    }

    public static IReadOnlyList<AlertMessage> TakeAlerts(this ITempDataDictionary tempData)
    {
        ArgumentNullException.ThrowIfNull(tempData);

        var alerts = Read(tempData.Peek(Key));
        tempData.Remove(Key);

        return alerts;
    }

    private static List<AlertMessage> Read(object? raw)
    {
        if (raw is not string json)
        {
            return [];
        }
        try
        {
            return JsonSerializer.Deserialize<List<AlertMessage>>(json) ?? [];
        }
        catch (JsonException) // Bad cookie won't break the page
        {
            return [];
        }
    }
}
