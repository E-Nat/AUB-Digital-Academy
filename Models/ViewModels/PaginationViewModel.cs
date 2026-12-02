namespace AUBDigitalAcademy.Models.ViewModels;

public class PaginationViewModel
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalCount { get; set; }
    public string Action { get; set; } = "Index";
    public string? Controller { get; set; }
    public string ItemLabel { get; set; } = "items";
    public Dictionary<string, string?> RouteValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling((double)TotalCount / PageSize)) : 1;
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;
    public int FirstItemIndex => TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;
    public int LastItemIndex => Math.Min(TotalCount, Page * PageSize);

    public Dictionary<string, string?> BuildRouteValues(int targetPage)
    {
        var values = new Dictionary<string, string?>(RouteValues, StringComparer.OrdinalIgnoreCase)
        {
            ["page"] = targetPage.ToString()
        };
        if (PageSize != 20)
        {
            values["pageSize"] = PageSize.ToString();
        }
        return values;
    }
}
