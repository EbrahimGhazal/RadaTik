using Microsoft.AspNetCore.Http;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public interface ICustomerServiceSettingsSaveService
{
    void ApplyForm(
        NetworkCustomerServiceSettings model,
        IFormCollection form,
        out CustomerServiceSettingsFormPayload payload);

    Task<CustomerServiceSettingsSaveResult> SaveFullAsync(
        int networkId,
        NetworkCustomerServiceSettings settings,
        CustomerServiceSettingsFormPayload payload,
        CancellationToken ct = default);
}
