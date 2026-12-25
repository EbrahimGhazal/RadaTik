using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Moq;
using RadaTik.Models;
using RadaTik.Services.CustomerService;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CustomerServiceSettingsSaveServiceTests
{
    [Fact]
    public void SuccessMessage_IncludesCounts()
    {
        CustomerServiceSettingsSaveResult result = new()
        {
            AgentsSaved = 2,
            KnowledgeSaved = 1,
            AddedKnowledge = true
        };

        Assert.Contains("2 دور", result.SuccessMessage);
        Assert.Contains("1 بند معرفة", result.SuccessMessage);
        Assert.Contains("بند جديد", result.SuccessMessage);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public void ErrorMessage_WhenAgentsFailed_UsesEntitlementText()
    {
        CustomerServiceSettingsSaveResult result = new()
        {
            AgentsFailed = 2,
            AgentsEntitlementFailed = 2
        };

        Assert.NotNull(result.ErrorMessage);
        Assert.Contains("اشتراك", result.ErrorMessage);
    }

    [Fact]
    public void ApplyForm_MapsSettingsBoolsAgentsAndNewKnowledge()
    {
        CustomerServiceSettingsSaveService sut = new(
            Mock.Of<ICustomerServiceOpsService>(),
            Mock.Of<ICustomerServiceAiTeamService>());

        NetworkCustomerServiceSettings model = new();
        FormCollection form = new(new Dictionary<string, StringValues>
        {
            [nameof(NetworkCustomerServiceSettings.AiEmployeeEnabled)] = "true",
            [nameof(NetworkCustomerServiceSettings.DailySummaryEnabled)] = "on",
            ["agents[0].Id"] = "7",
            ["agents[0].DisplayName"] = "نور",
            ["agents[0].SortOrder"] = "1",
            ["agents[0].Gender"] = ((int)AiEmployeeGender.Female).ToString(),
            ["agents[0].IsEnabled"] = "true",
            ["agents[0].AllowReply"] = "1",
            ["newKnowledge.Title"] = "عنوان",
            ["newKnowledge.Body"] = "نص",
            ["newKnowledge.IsEnabled"] = "true"
        });

        sut.ApplyForm(model, form, out CustomerServiceSettingsFormPayload payload);

        Assert.True(model.AiEmployeeEnabled);
        Assert.True(model.DailySummaryEnabled);
        Assert.False(model.ProactiveOfflineEnabled);
        Assert.Single(payload.Agents);
        Assert.Equal(7, payload.Agents[0].Id);
        Assert.Equal("نور", payload.Agents[0].DisplayName);
        Assert.True(payload.Agents[0].AllowReply);
        Assert.NotNull(payload.NewKnowledge);
        Assert.Equal("عنوان", payload.NewKnowledge!.Title);
        Assert.Equal("نص", payload.NewKnowledge.Body);
    }
}
