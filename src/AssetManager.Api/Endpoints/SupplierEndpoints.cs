using AssetManager.Api.Auth;
using AssetManager.Data;
using AssetManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace AssetManager.Api.Endpoints;

/// <summary>Nhà cung cấp, đơn vị bảo hành và thông tin liên hệ.</summary>
public static class SupplierEndpoints
{
    public static void MapSupplierEndpoints(this WebApplication app)
    {
        app.MapGet("/api/suppliers", async (AppDbContext db) =>
                Results.Ok((await db.Suppliers.OrderBy(s => s.Name).ToListAsync()).Select(Views.SupplierView)))
            .RequireAuthorization(Policies.BranchRead);

        app.MapPost("/api/suppliers", async (SupplierRequest req, AppDbContext db) =>
        {
            var supplier = new Supplier(req.Name);
            supplier.Update(req.Name, req.TaxCode, req.Address, req.ContactName, req.Phone, req.Zalo, req.Email, req.Note);
            db.Suppliers.Add(supplier);
            await db.SaveChangesAsync();
            return Results.Ok(Views.SupplierView(supplier));
        }).RequireAuthorization(Policies.SupplierWrite);

        app.MapPut("/api/suppliers/{id:guid}", async (Guid id, SupplierRequest req, AppDbContext db) =>
        {
            var supplier = await db.Suppliers.FindAsync(id);
            if (supplier is null) return Results.NotFound();
            supplier.Update(req.Name, req.TaxCode, req.Address, req.ContactName, req.Phone, req.Zalo, req.Email, req.Note);
            supplier.SetActive(req.IsActive);
            await db.SaveChangesAsync();
            return Results.Ok(Views.SupplierView(supplier));
        }).RequireAuthorization(Policies.SupplierWrite);
    }
}
