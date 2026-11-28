namespace StockMarket.Web.Models.Alerts;

public sealed record AlertMessage(AlertLevel Level, string Text);
