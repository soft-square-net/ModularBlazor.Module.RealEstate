using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Config;

public sealed class PortalAgencyConfiguration : IEntityTypeConfiguration<PortalAgency>
{
    public void Configure(EntityTypeBuilder<PortalAgency> agency)
    {
        agency.ToTable("portal_agencies");
        agency.Property(a => a.Slug).HasMaxLength(PortalAgency.SlugMaxLength);
        agency.Property(a => a.NameAr).HasMaxLength(PortalAgency.NameMaxLength);
        agency.Property(a => a.NameEn).HasMaxLength(PortalAgency.NameMaxLength);
        agency.Property(a => a.Phone).HasMaxLength(PortalAgency.PhoneMaxLength);
        agency.Property(a => a.Website).HasMaxLength(PortalAgency.UrlMaxLength);
        agency.Property(a => a.BaseUrl).HasMaxLength(PortalAgency.UrlMaxLength);
        agency.Property(a => a.RemoteTenant).HasMaxLength(PortalAgency.RemoteTenantMaxLength);
        agency.Property(a => a.TokenUrl).HasMaxLength(PortalAgency.UrlMaxLength);
        agency.Property(a => a.ClientId).HasMaxLength(PortalAgency.ClientIdMaxLength);
        agency.Property(a => a.ProtectedSecret).HasMaxLength(PortalAgency.SecretMaxLength);
        agency.Property(a => a.Scope).HasMaxLength(PortalAgency.ScopeMaxLength);
        agency.Property(a => a.ListAgentUserId).HasMaxLength(PortalAgency.UserIdLength);
        agency.Property(a => a.DefaultCurrency).HasMaxLength(3);
        agency.Property(a => a.AgreementVersion).HasMaxLength(PortalAgency.AgreementVersionMaxLength);
        agency.Property(a => a.AgreementBy).HasMaxLength(PortalAgency.UserIdLength);
        agency.Property(a => a.CopyAgreementVersion).HasMaxLength(PortalAgency.AgreementVersionMaxLength);
        agency.Property(a => a.CopyAgreementBy).HasMaxLength(PortalAgency.UserIdLength);
        agency.Property(a => a.Version).IsConcurrencyToken();
        agency.Ignore(a => a.SourceName);
        agency.Ignore(a => a.HasSecret);
        agency.Ignore(a => a.IsDeleted);
        agency.HasIndex(a => new { a.TenantId, a.Slug }).IsUnique();
    }
}
