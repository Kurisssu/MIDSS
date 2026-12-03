using Midss.Core.Services;

namespace Midss.Tests.TestSupport;

internal sealed class FakeTenantContext : ITenantContext
{
    public FakeTenantContext(Guid? institutionId = null, bool isSuperAdmin = false)
    {
        InstitutionId = institutionId;
        IsSuperAdmin = isSuperAdmin;
    }

    public Guid? InstitutionId { get; }

    public bool IsSuperAdmin { get; }
}
