using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Auth;

/// <summary>Chuyển lỗi nghiệp vụ và lỗi tranh chấp dữ liệu thành phản hồi HTTP có nội dung tiếng Việt.</summary>
public sealed class ErrorHandlingMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DomainRuleException ex)
        {
            await Write(context, 422, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await Write(context, 409, "Dữ liệu vừa được người khác thay đổi. Vui lòng tải lại và thử lại.");
        }
        catch (UnauthorizedAccessException)
        {
            await Write(context, 403, "Không đủ quyền thực hiện thao tác này.");
        }
    }

    private static Task Write(HttpContext context, int status, string message)
    {
        if (context.Response.HasStarted)
            return Task.CompletedTask;
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error = message });
    }
}
