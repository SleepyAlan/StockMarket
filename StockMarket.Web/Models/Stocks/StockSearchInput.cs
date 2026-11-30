using Microsoft.AspNetCore.Mvc;
using StockMarket.Web.Models.Shared;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Stocks;

/// <summary>The search page's input model. Query parameter is set in StockSearchFormModel. </summary>
public sealed class StockSearchInput
{
    [FromQuery(Name = StockSearchFormModel.QueryParameter)]
    [StringLength(StockSearchFormModel.MaxLength, ErrorMessage = "Keep searches to {1} characters or fewer.")]
    public string? Query { get; set; }
}
