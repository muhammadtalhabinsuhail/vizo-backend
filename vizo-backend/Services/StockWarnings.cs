using Microsoft.EntityFrameworkCore;
using vizo_backend.Models;

namespace vizo_backend.Services;

/// <summary>
/// THE WARNING AT THE TOP OF AN ORDER (the owner, 19 Dec): until now nobody was
/// told an item was missing until Dispatch was pressed and refused. Every order
/// that has not left yet is measured, from the moment it is written, against
/// the shelf it will be sent from, and each short item comes with what to do:
///
///   RECEIVE   enough is already on its way there in a transfer -- receive it;
///   TRANSFER  another selling place holds some -- how many, from where;
///   PURCHASE  what no place holds -- how many to buy.
///
/// One item can need all three. WHICH SHELF: once an order is confirmed, the
/// place chosen at confirmation (its LocationId); before that nobody has chosen
/// yet, so the order department, which is where an order is packed by default.
/// Nothing here blocks anything: Confirm and Dispatch keep their own checks.
/// </summary>
public static class StockWarnings
{
    private static readonly string[] PlaceChosen =
        { OrderWorkflow.Confirmed, OrderWorkflow.Invoiced, OrderWorkflow.AtOrderDept };

    /// <summary>Orders whose goods have not left: everything open, and drafts.</summary>
    private static readonly string[] Watched =
        StockAvailability.OpenStatuses.Append(OrderWorkflow.Draft).ToArray();

    /// <summary>
    /// The warnings on the given orders. Orders with nothing short, and orders
    /// that have left or were called off, are simply not in the answer.
    /// </summary>
    public static async Task<List<OrderStockWarning>> ForAsync(AppDbContext db, IQueryable<SalesOrder> orders)
    {
        var open = await orders.AsNoTracking()
            .Where(o => Watched.Contains(o.Status.StatusKey))
            .Select(o => new { o.OrderId, o.OrderNo, o.LocationId, StatusKey = o.Status.StatusKey })
            .ToListAsync();
        if (open.Count == 0) return new();

        var orderIds = open.Select(o => o.OrderId).ToList();
        /* Two lines of one item are one demand on the shelf. */
        var wanted = await db.SalesOrderItems.AsNoTracking()
            .Where(l => orderIds.Contains(l.OrderId))
            .GroupBy(l => new { l.OrderId, l.ProductId, l.Product.ProductName, l.Product.Sku })
            .Select(g => new
            {
                g.Key.OrderId, g.Key.ProductId, g.Key.ProductName, g.Key.Sku,
                Qty = g.Sum(l => l.Quantity), First = g.Min(l => l.LineNo)
            })
            .ToListAsync();

        var places = await StockAvailability.PlacesAsync(db);
        var productIds = wanted.Select(w => w.ProductId).Distinct().ToList();
        var placeIds = places.Select(p => p.Id).Union(open.Select(o => o.LocationId)).ToList();
        var onHand = await StockAvailability.OnHandAsync(db, productIds, placeIds);
        var names = await db.Locations.AsNoTracking()
            .Where(l => placeIds.Contains(l.LocationId))
            .ToDictionaryAsync(l => l.LocationId, l => l.LocationName);

        /* Goods in a van are on neither shelf (CreateTransfer). Without this the
           warning would keep asking for a transfer that was already sent. */
        var moving = await db.StockTransferItems.AsNoTracking()
            .Where(i => i.Transfer.Status.StatusKey == "IN_TRANSIT" && productIds.Contains(i.ProductId))
            .Select(i => new
            {
                i.ProductId, i.Quantity, i.TransferId, i.Transfer.TransferNo, i.Transfer.ToLocationId
            })
            .ToListAsync();

        var dept = places.FirstOrDefault(p => p.Kind == StockAvailability.DepartmentKind);
        var result = new List<OrderStockWarning>();

        foreach (var o in open)
        {
            var placeId = PlaceChosen.Contains(o.StatusKey) || dept is null ? o.LocationId : dept.Id;
            var items = new List<StockWarningItem>();

            foreach (var w in wanted.Where(w => w.OrderId == o.OrderId).OrderBy(w => w.First))
            {
                var here = onHand.GetValueOrDefault((w.ProductId, placeId));
                if (here >= w.Qty) continue;

                var arriving = moving.Where(m => m.ProductId == w.ProductId && m.ToLocationId == placeId).ToList();
                var left = Math.Max(0, w.Qty - here - arriving.Sum(m => m.Quantity));

                /* Fullest place first, so an item comes in as few vans as it can. */
                var sources = new List<StockWarningSource>();
                foreach (var p in places.Where(p => p.Id != placeId)
                             .OrderByDescending(p => onHand.GetValueOrDefault((w.ProductId, p.Id))))
                {
                    var there = onHand.GetValueOrDefault((w.ProductId, p.Id));
                    if (there <= 0 || left <= 0) break;
                    var move = Math.Min(there, left);
                    sources.Add(new StockWarningSource(p.Id, p.Name, there, move));
                    left -= move;
                }

                items.Add(new StockWarningItem(
                    w.ProductId, w.ProductName, w.Sku, w.Qty, here, w.Qty - here,
                    arriving.Select(m => new StockWarningArrival(m.TransferId, m.TransferNo, m.Quantity)).ToList(),
                    sources, left));
            }

            if (items.Count > 0)
                result.Add(new OrderStockWarning(
                    o.OrderId, o.OrderNo, placeId, names.GetValueOrDefault(placeId, "the dispatch place"), items));
        }
        return result;
    }
}

public record OrderStockWarning(
    int OrderId, string OrderNo, int PlaceId, string PlaceName, List<StockWarningItem> Items);

/// <summary>One short item. Purchase is what no place holds and nothing is bringing.</summary>
public record StockWarningItem(
    int ProductId, string Name, string? Sku, int Needed, int OnHand, int ShortBy,
    List<StockWarningArrival> Arriving, List<StockWarningSource> TransferFrom, int Purchase);

/// <summary>Another place that holds some: Qty is there, Move is how many to bring.</summary>
public record StockWarningSource(int LocationId, string Name, int Qty, int Move);

public record StockWarningArrival(int TransferId, string TransferNo, int Qty);
