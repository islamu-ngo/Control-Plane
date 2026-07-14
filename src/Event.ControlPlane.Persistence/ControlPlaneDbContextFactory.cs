// ABOUTME: Creates the Control Plane DbContext for EF Core design-time commands.
// ABOUTME: Requires an explicit environment connection string so tooling never embeds credentials.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Event.ControlPlane.Persistence;

public sealed class ControlPlaneDbContextFactory : IDesignTimeDbContextFactory<ControlPlaneDbContext>
{
    public ControlPlaneDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__ControlPlaneDb")
            ?? Environment.GetEnvironmentVariable("CONTROL_PLANE_DB_CONNECTION_STRING")
            ?? throw new InvalidOperationException(
                "Set ConnectionStrings__ControlPlaneDb or CONTROL_PLANE_DB_CONNECTION_STRING for EF tooling.");

        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>();
        PersistenceServicesRegistration.ConfigureDatabase(options, connectionString);
        return new ControlPlaneDbContext(options.Options);
    }
}
