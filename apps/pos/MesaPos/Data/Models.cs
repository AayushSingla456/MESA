// MESA POS — data models (mirror packages/shared types)
namespace MesaPos.Data;

public sealed record Location(string Id, string Name, string Slug);

public sealed record MenuCategory(string Id, string Name, int SortOrder);

public sealed record MenuItem(
    string Id,
    string Name,
    string? Description,
    decimal Price,
    bool Available,
    string? CategoryId
);

public sealed record DiningTable(string Id, string Name, int Seats);

public sealed record OrderItem(
    string Id,
    string OrderId,
    string ItemName,
    decimal UnitPrice,
    int Qty
);

public sealed record Order(
    string Id,
    string LocationId,
    string Source,
    string? TableId,
    string Status,
    decimal Subtotal,
    decimal Total,
    string? Notes,
    string CreatedAt,
    IReadOnlyList<OrderItem> Items
)
{
    public bool IsLive => Status is "pending" or "preparing" or "ready";
}
