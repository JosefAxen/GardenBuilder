using GardenBuilder.Modules.Leads.Domain;
using Microsoft.EntityFrameworkCore;

namespace GardenBuilder.Modules.Leads.Infrastructure;

internal sealed class LeadsDbContext(DbContextOptions<LeadsDbContext> options) : DbContext(options)
{
    public DbSet<QuoteCase> QuoteCases => Set<QuoteCase>();

    public DbSet<QuoteRequest> QuoteRequests => Set<QuoteRequest>();

    public DbSet<QuoteCaseEvent> QuoteCaseEvents => Set<QuoteCaseEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(LeadsModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LeadsDbContext).Assembly);
    }
}
