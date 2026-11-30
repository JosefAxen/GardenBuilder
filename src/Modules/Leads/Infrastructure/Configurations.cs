using System.Text.Json;
using GardenBuilder.Contracts.Pricing;
using GardenBuilder.Modules.Leads.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GardenBuilder.Modules.Leads.Infrastructure;

/// <summary>Records stored as jsonb text. They never change after saving, so comparing the JSON is enough.</summary>
internal static class JsonColumn
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static ValueConverter<T, string> Converter<T>() where T : class => new(
        value => JsonSerializer.Serialize(value, Options),
        text => JsonSerializer.Deserialize<T>(text, Options)!);

    public static ValueComparer<T> Comparer<T>() where T : class => new(
        (a, b) => JsonSerializer.Serialize(a, Options) == JsonSerializer.Serialize(b, Options),
        value => JsonSerializer.Serialize(value, Options).GetHashCode(StringComparison.Ordinal),
        value => value);

    public static PropertyBuilder<T> AsJson<T>(this PropertyBuilder<T> property) where T : class =>
        property.HasColumnType("jsonb").HasConversion(Converter<T>(), Comparer<T>());
}

internal sealed class QuoteCaseConfiguration : IEntityTypeConfiguration<QuoteCase>
{
    public void Configure(EntityTypeBuilder<QuoteCase> builder)
    {
        builder.ToTable("quote_cases");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Status).HasMaxLength(32).HasConversion(s => CaseStatuses.ToCode(s), t => CaseStatuses.Parse(t));
        builder.Property(c => c.Contact).AsJson();
        builder.HasIndex(c => c.DesignId).IsUnique();
        builder.HasIndex(c => c.CustomerId);
        builder.HasIndex(c => c.UpdatedAt);
        builder.HasMany(c => c.Requests).WithOne().HasForeignKey(r => r.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(c => c.Events).WithOne().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Requests).HasField("_requests");
        builder.Navigation(c => c.Events).HasField("_events");
        builder.Ignore(c => c.IsClosed);
        // PostgreSQL's row version (xmin): a save from an older copy of the case fails instead of overwriting a newer
        // update, for example staff marking it read just as the customer sends an update.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class QuoteRequestConfiguration : IEntityTypeConfiguration<QuoteRequest>
{
    public void Configure(EntityTypeBuilder<QuoteRequest> builder)
    {
        builder.ToTable("quote_requests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Price).AsJson();
        builder.Property(r => r.Contact).AsJson();
        builder.HasIndex(r => new { r.CaseId, r.Number }).IsUnique();
        builder.HasIndex(r => r.SubmittedAt);
    }
}

internal sealed class QuoteCaseEventConfiguration : IEntityTypeConfiguration<QuoteCaseEvent>
{
    public void Configure(EntityTypeBuilder<QuoteCaseEvent> builder)
    {
        builder.ToTable("quote_case_events");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Type).HasMaxLength(32);
        builder.Property(e => e.From).HasMaxLength(32).HasConversion(s => s == null ? null : CaseStatuses.ToCode(s.Value), t => t == null ? null : CaseStatuses.Parse(t));
        builder.Property(e => e.To).HasMaxLength(32).HasConversion(s => s == null ? null : CaseStatuses.ToCode(s.Value), t => t == null ? null : CaseStatuses.Parse(t));
        builder.HasIndex(e => e.CaseId);
    }
}
