using Geef.Atelier.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Geef.Atelier.Tests.Persistence;

/// <summary>Reads how many orders hold a research reservation, to check what the reservation methods of the repository did.</summary>
internal static class ResearchReservationCount
{
    /// <summary>Number of orders whose <c>ResearchAt</c> lies at or after <paramref name="since"/>.</summary>
    public static Task<int> CountResearchSinceAsync(this AtelierDbContext db, DateTimeOffset since)
    {
        var from = since.ToUniversalTime();
        return db.Orders.AsNoTracking().CountAsync(o => o.ResearchAt != null && o.ResearchAt >= from);
    }
}
