using Microsoft.Extensions.DependencyInjection;
using RadaTik.Services.MikroTik;

namespace RadaTik.Services;

public static class MikroTikServiceCollectionExtensions
{
    public static IServiceCollection AddMikroTikServices(this IServiceCollection services)
    {
        services.AddScoped<MikroTikConnectionSupport>();
        services.AddScoped<IMikroTikProbeService, MikroTikProbeService>();
        services.AddScoped<MikroTikService>();
        services.AddScoped<MikroTikProfilesService>();
        services.AddScoped<MikroTikSectorsService>();
        services.AddScoped<MikroTikUserService>();
        services.AddScoped<MikroTikUserImportService>();
        services.AddScoped<MikroTikUsersFacade>();

        services.AddScoped<IMikroTikPppoeUserService>(sp => sp.GetRequiredService<MikroTikUserService>());
        services.AddScoped<IMikroTikUserImportService>(sp => sp.GetRequiredService<MikroTikUserImportService>());
        services.AddScoped<IMikroTikProfilesService>(sp => sp.GetRequiredService<MikroTikProfilesService>());
        services.AddScoped<IMikroTikProfileSyncService>(sp => sp.GetRequiredService<IMikroTikProfilesService>());
        services.AddScoped<IMikroTikUsersService>(sp => sp.GetRequiredService<MikroTikUsersFacade>());
        services.AddScoped<IMikroTikSectorService>(sp => sp.GetRequiredService<MikroTikSectorsService>());
        services.AddScoped<IMikroTikServerDeleteService, MikroTikServerDeleteService>();
        services.AddScoped<IMikroTikServerBackupService, MikroTikServerBackupService>();
        services.AddScoped<IMikroTikServerCatalogService, MikroTikServerCatalogService>();
        services.AddScoped<IMikroTikServerProvisionService, MikroTikServerProvisionService>();
        services.AddScoped<IMikroTikServerExcelImportService, MikroTikServerExcelImportService>();

        return services;
    }
}
