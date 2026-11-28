using AssetManager.Api.Auth;
using AssetManager.Data.Auditing;
using AssetManager.Data.Repositories;

namespace AssetManager.Api.Endpoints;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/notifications").RequireAuthorization(Policies.PasswordChangeAllowed);

        group.MapGet("/", async (ICurrentUser me, INotificationRepository notes) =>
        {
            if (me.UserId is not { } userId)
                return Responses.Error(401, "Phiên không hợp lệ.");

            var items = await notes.ListForUserAsync(userId, 100);
            return Results.Ok(items.Select(n => new { n.Id, n.Message, n.CreatedAtUtc, n.ReadAtUtc }));
        });

        group.MapPost("/{id:guid}/read", async (Guid id, ICurrentUser me, INotificationRepository notes, IUnitOfWork uow) =>
        {
            if (me.UserId is not { } userId)
                return Responses.Error(401, "Phiên không hợp lệ.");

            var notification = await notes.GetForUserAsync(id, userId);
            if (notification is null)
                return Results.NotFound();

            notification.MarkRead(DateTimeOffset.UtcNow);
            await uow.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
