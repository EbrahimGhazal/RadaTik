using RadaTik.Navigation;
using Xunit;

namespace RadaTik.Tests.Navigation;

public sealed class RoleNavSearchBuilderTests
{
    [Fact]
    public void Build_IncludesAliasesAndDeepWhatsAppLinks()
    {
        SidebarNavViewModel sidebar = new()
        {
            Role = CompanySidebarRole.Admin,
            Sections =
            [
                new SidebarSectionVm
                {
                    Key = "network",
                    Title = "الشبكة",
                    Entries =
                    [
                        new SidebarEntryVm
                        {
                            IsDropdown = true,
                            DropdownTitle = "MikroTik",
                            DropdownIcon = "fas fa-server",
                            Children =
                            [
                                new SidebarLinkVm
                                {
                                    Key = "admin-mt-servers",
                                    Title = "الخوادم",
                                    Href = "/networkManager/mikrotikServers",
                                    IconClass = "fas fa-server",
                                    SearchAliases = RoleNavSearchAliasMap.For("admin-mt-servers", "الخوادم")
                                }
                            ]
                        }
                    ]
                },
                new SidebarSectionVm
                {
                    Key = "subscribers",
                    Title = "المشتركون",
                    Entries =
                    [
                        new SidebarEntryVm
                        {
                            Link = new SidebarLinkVm
                            {
                                Key = "admin-presence",
                                Title = "صفحات التواصل",
                                Href = "/networkManager/clientPresence",
                                IconClass = "fas fa-thumbs-up",
                                SearchAliases = RoleNavSearchAliasMap.For("admin-presence", "صفحات التواصل")
                            }
                        }
                    ]
                },
                new SidebarSectionVm
                {
                    Key = "finance",
                    Title = "المالية",
                    Entries =
                    [
                        new SidebarEntryVm
                        {
                            Link = new SidebarLinkVm
                            {
                                Key = "admin-renewal-reminders",
                                Title = "تذكير تجديد المشتركين",
                                Href = "/networkManager/renewalReminders",
                                IconClass = "fas fa-bell",
                                SearchAliases = RoleNavSearchAliasMap.For(
                                    "admin-renewal-reminders",
                                    "تذكير تجديد المشتركين")
                            }
                        }
                    ]
                }
            ]
        };

        RoleNavSearchViewModel result = RoleNavSearchBuilder.Build(sidebar);

        Assert.Contains(result.Items, i => i.Id == "group:MikroTik");
        Assert.Contains(
            result.Items,
            i => i.Id == "deep:client-whatsapp-link" &&
                 i.Href.Contains("tab=social", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            result.Items,
            i => i.Id == "deep:manager-whatsapp-api" &&
                 i.Href.EndsWith("#renewal-whatsapp", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            result.Items,
            i => i.Keywords.Any(k => k.Contains("مايكروتك", StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(
            result.Items,
            i => i.Keywords.Any(k => k.Contains("واتساب", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Build_WorksForClientPortalCatalogShape()
    {
        SidebarNavViewModel sidebar = new()
        {
            Role = CompanySidebarRole.Client,
            Sections =
            [
                new SidebarSectionVm
                {
                    Key = "do",
                    Title = "ماذا تريد؟",
                    Entries =
                    [
                        new SidebarEntryVm
                        {
                            Link = new SidebarLinkVm
                            {
                                Key = "cp-renew",
                                Title = "جدّد اشتراكي",
                                Href = "/client/renew",
                                IconClass = "fas fa-sync-alt",
                                SearchAliases = RoleNavSearchAliasMap.For("cp-renew", "جدّد اشتراكي")
                            }
                        }
                    ]
                }
            ]
        };

        RoleNavSearchViewModel result = RoleNavSearchBuilder.Build(sidebar);

        Assert.Contains(result.Items, i => i.Id == "cp-renew");
        Assert.Contains(
            result.Items,
            i => i.Keywords.Any(k => k.Contains("تجديد", StringComparison.OrdinalIgnoreCase)));
    }
}
