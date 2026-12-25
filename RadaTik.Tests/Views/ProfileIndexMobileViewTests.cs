using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ProfileIndexMobileViewTests
{
    [Fact]
    public void CompanyAdminProfileIndex_RemovesOldCurrencyAndKeepsMobileActions()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Index.cshtml"));
        Assert.Contains("radtk-page-profile-index", view);
        Assert.Contains("profile-index-cards.css", view);
        Assert.Contains("ل.س.ج", view);
        Assert.Contains("action-btn__text", view);
        Assert.Contains("profile-select-hit", view);
        Assert.Contains("initProfilesTableIfDesktop", view);
        Assert.Contains("max-width: 1199.98px", view);
        Assert.Contains("responsive: false", view);
        Assert.DoesNotContain("price-old-hint", view);
        Assert.DoesNotContain("ل.س جديد", view);
        Assert.DoesNotContain("قديم:", view);
    }

    [Fact]
    public void CompanyAdminProfileIndex_ImportButtonsWorkWithoutInlineHandlers()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Index.cshtml"));
        Assert.DoesNotContain("onclick=", view);
        Assert.Contains("id=\"btnImportMikroTikProfiles\"", view);
        Assert.Contains("btnImportMikroTikProfiles", view);
        Assert.Contains("syncFromMikroTik()", view);
        Assert.Contains("js-open-profile-excel-import", view);
        Assert.Contains("js-profile-test-sync", view);
        Assert.Contains("js-alert-close", view);
        Assert.Contains("addEventListener('click'", view);
        Assert.Contains("bindProfileIndexActions", view);
    }

    [Fact]
    public void CompanyAdminProfileIndex_HasSubscriberVisibilityActionsWithoutInlineHandlers()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Index.cshtml"));
        string details = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Details.cshtml"));
        Assert.DoesNotContain("onclick=", view);
        Assert.Contains("ToggleSubscriberVisibility", view);
        Assert.Contains("BulkSetSubscriberVisibilityJson", view);
        Assert.Contains("js-profile-visibility-form", view);
        Assert.Contains("btnHideSelectedProfiles", view);
        Assert.Contains("btnShowSelectedProfiles", view);
        Assert.Contains("ظاهر للمشترك", view);
        Assert.Contains("مخفي عن المشترك", view);
        Assert.Contains("addEventListener('submit'", view);
        Assert.Contains("IsVisibleToSubscriber", details);
        Assert.Contains("ظاهر للمشترك", details);
    }

    [Fact]
    public void CompanyAdminProfileIndex_ActionIconsAreDistinctAndDescriptive()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Index.cshtml"));
        Assert.Contains("class=\"action-btn details\"", view);
        Assert.Contains("fas fa-circle-info", view);
        Assert.Contains("class=\"action-btn deploy\"", view);
        Assert.Contains("fas fa-server", view);
        Assert.Contains("fas fa-pen-to-square", view);
        Assert.Contains("fas fa-user-slash", view);
        Assert.Contains("fas fa-user-check", view);
        Assert.Contains("fas fa-trash-can", view);
        Assert.Contains("fas fa-clipboard-check", view);
        Assert.Contains("fas fa-magnifying-glass", view);
        Assert.DoesNotContain("action-btn view\" title=\"تفاصيل\"", view);
        Assert.DoesNotContain("action-btn view\" title=\"نشر على سيرفرات\"", view);
    }

    [Fact]
    public void CompanyAdminProfileCreateAndEdit_ButtonsWorkWithoutInlineHandlers()
    {
        string create = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Create.cshtml"));
        string edit = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Profile", "Edit.cshtml"));
        Assert.DoesNotContain("onclick=", create);
        Assert.DoesNotContain("onclick=", edit);
        Assert.Contains("id=\"btnCalculateRateLimit\"", create);
        Assert.Contains("id=\"btnCalculateRateLimit\"", edit);
        Assert.Contains("$('#prevTabBtn').on('click'", create);
        Assert.Contains("$('#nextTabBtn').on('click'", create);
        Assert.Contains("$('#prevTabBtn').on('click'", edit);
        Assert.Contains("$('#nextTabBtn').on('click'", edit);
    }

    [Fact]
    public void ProfileIndexCardsCss_ShowsActionsAndClampsCardToViewport()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "profile-index-cards.css"));
        Assert.Contains("max-width: 1199.98px", css);
        Assert.Contains("overflow: visible !important", css);
        Assert.Contains("td.radtk-col-actions", css);
        Assert.Contains("visibility: visible !important", css);
        Assert.Contains("grid-template-columns: minmax(0, 1fr) 2.5rem", css);
        Assert.Contains(".action-btn__text", css);
        Assert.Contains("price-old-hint", css);
        Assert.Contains("display: none !important", css);
    }

    private static string FindFile(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على ملف صفحة البروفايلات: " + Path.Combine(relativeParts));
    }
}
