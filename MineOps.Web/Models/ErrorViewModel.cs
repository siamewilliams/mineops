namespace MineOps.Web.Models;

public sealed class ErrorViewModel
{
    public string? RequestId { get; set; }
    public int StatusCode { get; set; }
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}
