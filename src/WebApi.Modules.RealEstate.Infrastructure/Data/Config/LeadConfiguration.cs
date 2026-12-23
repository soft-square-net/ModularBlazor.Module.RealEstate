using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Config;

public sealed class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> lead)
    {
        lead.ToTable("leads");
        lead.Property(l => l.Status).HasConversion<string>().HasMaxLength(16);
        lead.Property(l => l.Name).HasMaxLength(Lead.NameMaxLength);
        lead.Property(l => l.Phone).HasMaxLength(Lead.PhoneMaxLength);
        lead.Property(l => l.Email).HasMaxLength(Lead.EmailMaxLength);
        lead.Property(l => l.Message).HasMaxLength(Lead.MessageMaxLength);
        lead.Property(l => l.ConsentText).HasMaxLength(Lead.ConsentMaxLength);
        lead.Property(l => l.Language).HasMaxLength(Lead.LanguageMaxLength);
        lead.Property(l => l.Note).HasMaxLength(Lead.NoteMaxLength);
        lead.Property(l => l.AgentKey).HasMaxLength(Lead.UserIdLength);
        lead.Property(l => l.AssignedUserId).HasMaxLength(Lead.UserIdLength);
        lead.Property(l => l.AssignedBy).HasMaxLength(Lead.UserIdLength);
        lead.Property(l => l.UnitPath).HasMaxLength(UnitPathRules.MaxLength);
        lead.Ignore(l => l.Scopes);
        lead.HasIndex(l => new { l.TenantId, l.AssignedUserId });
        lead.Property(l => l.SourceName).HasMaxLength(Lead.SourceNameMaxLength);
        lead.Property(l => l.ForwardError).HasMaxLength(Lead.ForwardErrorMaxLength);
        lead.Property(l => l.ForwardStatus).HasConversion<string>().HasMaxLength(16).HasDefaultValue(LeadForwardStatus.None);
        lead.HasIndex(l => new { l.TenantId, l.ForwardStatus, l.NextForwardAt });
        lead.Property(l => l.Version).IsConcurrencyToken();
        // No foreign key to the listing: a lead outlives a deleted listing until its retention ends (or it is erased on request).
        lead.HasIndex(l => l.ListingId);
        lead.HasIndex(l => l.ExpiresAt);
    }
}
