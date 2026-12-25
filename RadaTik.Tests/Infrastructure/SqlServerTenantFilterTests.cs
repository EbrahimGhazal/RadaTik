using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RadaTik.Data;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class SqlServerTenantFilterTests
{
    private const string DatabaseName = "RadaTikPhase4SqlTests";
    private static readonly SemaphoreSlim DatabaseGate = new(1, 1);

    [Fact]
    public async Task SqlServer_TenantFilter_HidesClientsFromOtherNetworks()
    {
        string connectionString = await PrepareDatabaseAsync();
        if (connectionString.Length == 0)
        {
            return;
        }

        await DatabaseGate.WaitAsync();
        try
        {
            await using ApplicationDbContext db = CreateContext(connectionString);

            Assert.True(await db.Database.CanConnectAsync());

            Network networkA = new() { Name = "شبكة أ " + Guid.NewGuid().ToString("N")[..8] };
            Network networkB = new() { Name = "شبكة ب " + Guid.NewGuid().ToString("N")[..8] };
            db.Networks.AddRange(networkA, networkB);
            await db.SaveChangesAsync();

            MikroTikServer serverA = CreateServer("سيرفر أ", networkA.Id);
            MikroTikServer serverB = CreateServer("سيرفر ب", networkB.Id);
            db.MikroTikServers.AddRange(serverA, serverB);
            await db.SaveChangesAsync();

            Profile profileA = new() { Name = "باقة أ " + Guid.NewGuid().ToString("N")[..8], NetworkId = networkA.Id, MikroTikServerId = serverA.Id };
            Profile profileB = new() { Name = "باقة ب " + Guid.NewGuid().ToString("N")[..8], NetworkId = networkB.Id, MikroTikServerId = serverB.Id };
            db.Profiles.AddRange(profileA, profileB);
            await db.SaveChangesAsync();

            string suffix = Guid.NewGuid().ToString("N")[..8];
            string userA = "sql-a-" + suffix;
            string userB = "sql-b-" + suffix;
            db.Clients.Add(CreateClient("مشترك أ", userA, networkA.Id, profileA.Id));
            db.Clients.Add(CreateClient("مشترك ب", userB, networkB.Id, profileB.Id));
            await db.SaveChangesAsync();

            CurrentNetworkScope scope = new();
            scope.SetScope(isFilterActive: true, bypassAllNetworks: false, [networkA.Id]);
            db.ApplyNetworkScope(scope);

            List<string> visible = await db.Clients
                .Where(c => c.UserName == userA || c.UserName == userB)
                .Select(c => c.Name!)
                .ToListAsync();

            Assert.Single(visible);
            Assert.Equal("مشترك أ", visible[0]);

            Client? foundOwn = await db.Clients.FirstOrDefaultAsync(c => c.UserName == userA);
            Client? foundOther = await db.Clients.FirstOrDefaultAsync(c => c.UserName == userB);
            Assert.NotNull(foundOwn);
            Assert.Null(foundOther);

            int hiddenTotal = await db.Clients.IgnoreQueryFilters()
                .CountAsync(c => c.UserName == userA || c.UserName == userB);
            Assert.Equal(2, hiddenTotal);
        }
        finally
        {
            DatabaseGate.Release();
        }
    }

    [Fact]
    public async Task SqlServer_HealthConnection_CanReachDedicatedDatabase()
    {
        string connectionString = await PrepareDatabaseAsync();
        if (connectionString.Length == 0)
        {
            return;
        }

        await DatabaseGate.WaitAsync();
        try
        {
            await using ApplicationDbContext db = CreateContext(connectionString);
            Assert.True(await db.Database.CanConnectAsync());
            Assert.Equal(1, await db.Database.SqlQueryRaw<int>("SELECT 1 AS [Value]").SingleAsync());
        }
        finally
        {
            DatabaseGate.Release();
        }
    }

    private static async Task<string> PrepareDatabaseAsync()
    {
        string master = "Server=.;Database=master;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True;Connect Timeout=3;";
        if (!await CanReachLocalSqlServerAsync(master))
        {
            // CI runners may not have the local SQL Server used by this dedicated database.
            return string.Empty;
        }

        await DatabaseGate.WaitAsync();
        try
        {
            await using (SqlConnection connection = new(master))
            {
                await connection.OpenAsync();
                await using SqlCommand command = connection.CreateCommand();
                command.CommandText = $"""
                    IF DB_ID(N'{DatabaseName}') IS NOT NULL
                    BEGIN
                        ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                        DROP DATABASE [{DatabaseName}];
                    END
                    CREATE DATABASE [{DatabaseName}];
                    """;
                await command.ExecuteNonQueryAsync();
            }

            string connectionString =
                $"Server=.;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True;";
            await using ApplicationDbContext db = CreateContext(connectionString);
            // Match production startup: apply migrations, then repair columns that
            // the current model expects. Never point this at RadaTikDB or production.
            await db.Database.MigrateAsync();
            await SchemaColumnRepair.EnsurePendingColumnsAsync(db);
            return connectionString;
        }
        finally
        {
            DatabaseGate.Release();
        }
    }

    private static async Task<bool> CanReachLocalSqlServerAsync(string master)
    {
        try
        {
            await using SqlConnection connection = new(master);
            await connection.OpenAsync();
            return true;
        }
        catch (SqlException)
        {
            return false;
        }
    }

    private static ApplicationDbContext CreateContext(string connectionString)
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static MikroTikServer CreateServer(string name, int networkId) => new()
    {
        Name = name,
        Host = "10.0.0.1",
        User = "api",
        Pass = "pwd",
        NetworkId = networkId
    };

    private static Client CreateClient(string name, string userName, int networkId, int profileId) => new()
    {
        Name = name,
        UserName = userName,
        Password = "pwd",
        SID = "1234567890",
        PhoneNumber = "0999999999",
        ProfileId = profileId,
        NetworkId = networkId
    };
}
