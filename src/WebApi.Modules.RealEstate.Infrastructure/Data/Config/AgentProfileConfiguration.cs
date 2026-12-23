using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Config;

public sealed class AgentProfileConfiguration : IEntityTypeConfiguration<AgentProfile>
{
    public void Configure(EntityTypeBuilder<AgentProfile> profile)
    {
        profile.ToTable("agent_profiles");
        profile.Property(p => p.UserId).HasMaxLength(AgentProfile.UserIdLength);
        profile.Property(p => p.DisplayName).HasMaxLength(AgentProfile.NameMaxLength);
        profile.Property(p => p.OfficeName).HasMaxLength(AgentProfile.OfficeNameMaxLength);
        profile.Property(p => p.ConsentText).HasMaxLength(AgentProfile.ConsentMaxLength);
        profile.Property(p => p.Version).IsConcurrencyToken();
        profile.HasIndex(p => p.UserId).IsUnique();
        profile.HasIndex(p => p.MemberKey).IsUnique();
    }
}
