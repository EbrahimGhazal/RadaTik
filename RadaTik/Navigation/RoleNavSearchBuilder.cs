namespace RadaTik.Navigation;

/// <summary>
/// يبني فهرس بحث تنقّل من سايدبار الدور الحالي + روابط عميقة مساعدة.
/// قابل لإعادة الاستخدام لكل الأدوار التي يخدمها <see cref="ICompanySidebarNavBuilder"/>.
/// </summary>
public static class RoleNavSearchBuilder
{
    public static RoleNavSearchViewModel Build(SidebarNavViewModel sidebar)
    {
        Dictionary<string, string> hrefByKey = new(StringComparer.OrdinalIgnoreCase);
        List<RoleNavSearchItem> items = [];
        HashSet<string> seenHrefs = new(StringComparer.OrdinalIgnoreCase);

        foreach (SidebarSectionVm section in sidebar.Sections)
        {
            string sectionTitle = section.Title ?? "";
            foreach (SidebarEntryVm entry in section.Entries)
            {
                if (entry.IsDropdown)
                {
                    string dropdownTitle = entry.DropdownTitle ?? sectionTitle;
                    foreach (SidebarLinkVm child in entry.Children)
                    {
                        if (IsPlaceholder(child))
                        {
                            continue;
                        }

                        AddLink(items, seenHrefs, hrefByKey, child, dropdownTitle);
                    }

                    // جعل عنوان المجموعة قابلاً للبحث (مثلاً «MikroTik») ويوجّه لأول ابن ظاهر
                    SidebarLinkVm? first = entry.Children.FirstOrDefault(c => !IsPlaceholder(c));
                    if (first != null && !string.IsNullOrWhiteSpace(dropdownTitle))
                    {
                        string groupId = "group:" + (entry.DropdownTitle ?? section.Key);
                        if (items.All(i => !string.Equals(i.Id, groupId, StringComparison.OrdinalIgnoreCase)))
                        {
                            IReadOnlyList<string> groupAliases = RoleNavSearchAliasMap.For(null, dropdownTitle);
                            items.Add(new RoleNavSearchItem
                            {
                                Id = groupId,
                                Title = dropdownTitle,
                                Href = first.Href,
                                IconClass = string.IsNullOrWhiteSpace(entry.DropdownIcon)
                                    ? first.IconClass
                                    : entry.DropdownIcon!,
                                Section = sectionTitle,
                                Hint = "قسم في القائمة",
                                Keywords = BuildKeywords(dropdownTitle, null, groupAliases),
                                Kind = "nav"
                            });
                        }
                    }

                    continue;
                }

                if (entry.Link != null && !IsPlaceholder(entry.Link))
                {
                    AddLink(items, seenHrefs, hrefByKey, entry.Link, sectionTitle);
                }
            }
        }

        AppendDeepLinks(items, hrefByKey);

        return new RoleNavSearchViewModel
        {
            Role = sidebar.Role,
            Items = items
                .OrderBy(i => i.Section ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray()
        };
    }

    private static void AddLink(
        List<RoleNavSearchItem> items,
        HashSet<string> seenHrefs,
        Dictionary<string, string> hrefByKey,
        SidebarLinkVm link,
        string sectionTitle)
    {
        if (string.IsNullOrWhiteSpace(link.Href) || link.Href == "#")
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(link.Key))
        {
            hrefByKey[link.Key] = link.Href;
        }

        string id = !string.IsNullOrWhiteSpace(link.Key)
            ? link.Key!
            : "href:" + link.Href;

        if (!seenHrefs.Add(NormalizeHref(link.Href) + "|" + id))
        {
            return;
        }

        IReadOnlyList<string> aliases = link.SearchAliases.Count > 0
            ? link.SearchAliases
            : RoleNavSearchAliasMap.For(link.Key, link.Title);

        items.Add(new RoleNavSearchItem
        {
            Id = id,
            Title = link.Title,
            Href = link.Href,
            IconClass = string.IsNullOrWhiteSpace(link.IconClass) ? "fas fa-link" : link.IconClass,
            Section = sectionTitle,
            Hint = link.Hint,
            Keywords = BuildKeywords(link.Title, link.Hint, aliases),
            Kind = "nav"
        });
    }

    private static void AppendDeepLinks(
        List<RoleNavSearchItem> items,
        IReadOnlyDictionary<string, string> hrefByKey)
    {
        TryAddDeep(
            items,
            hrefByKey,
            preferKeys: ["admin-presence", "emp-presence"],
            id: "deep:client-whatsapp-link",
            title: "رابط واتساب للمشترك",
            icon: "fab fa-whatsapp",
            section: "المشتركون",
            hint: "صفحات التواصل ← تبويب السوشال",
            keywords: ["واتساب", "whatsapp", "رابط واتساب", "مشترك", "عميل", "صفحات التواصل", "فيسبوك"],
            mutateHref: href => AppendQuery(href, "tab", "social"));

        TryAddDeep(
            items,
            hrefByKey,
            preferKeys: ["admin-renewal-reminders", "emp-renewal-reminders"],
            id: "deep:manager-whatsapp-api",
            title: "واتساب تذكير التجديد (مدير الشركة)",
            icon: "fab fa-whatsapp",
            section: "المالية",
            hint: "إعداد API واتساب لتذكير المشتركين",
            keywords:
            [
                "واتساب", "whatsapp", "مدير الشركة", "تذكير", "تجديد", "api",
                "رابط واتساب", "تيليغرام"
            ],
            mutateHref: href => AppendHash(href, "renewal-whatsapp"));

        TryAddDeep(
            items,
            hrefByKey,
            preferKeys: ["admin-cs-settings", "emp-cs-settings"],
            id: "deep:ai-whatsapp-channels",
            title: "قنوات واتساب فريق AI",
            icon: "fab fa-whatsapp",
            section: "الذكاء الاصطناعي",
            hint: "إعدادات فريق AI ← القنوات",
            keywords: ["واتساب", "whatsapp", "ai", "قنوات", "فريق ai", "إعدادات"],
            mutateHref: href => AppendHash(href, "cs-sec-channels"));

        TryAddDeep(
            items,
            hrefByKey,
            preferKeys: ["admin-mt-servers", "emp-mt-servers"],
            id: "deep:mikrotik-hub",
            title: "تبويب MikroTik",
            icon: "fas fa-server",
            section: "الشبكة",
            hint: "خوادم وراوترات مايكروتك",
            keywords: ["مايكروتك", "ميكروتيك", "mikrotik", "تبويب", "راوتر", "سيرفر"],
            mutateHref: href => href);
    }

    private static void TryAddDeep(
        List<RoleNavSearchItem> items,
        IReadOnlyDictionary<string, string> hrefByKey,
        string[] preferKeys,
        string id,
        string title,
        string icon,
        string section,
        string hint,
        string[] keywords,
        Func<string, string> mutateHref)
    {
        if (items.Any(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        string? baseHref = null;
        foreach (string key in preferKeys)
        {
            if (hrefByKey.TryGetValue(key, out string? href) && !string.IsNullOrWhiteSpace(href))
            {
                baseHref = href;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(baseHref))
        {
            return;
        }

        items.Add(new RoleNavSearchItem
        {
            Id = id,
            Title = title,
            Href = mutateHref(baseHref),
            IconClass = icon,
            Section = section,
            Hint = hint,
            Keywords = BuildKeywords(title, hint, keywords),
            Kind = "deep"
        });
    }

    private static string[] BuildKeywords(string title, string? hint, IReadOnlyList<string> aliases)
    {
        return new[] { title, hint ?? "" }
            .Concat(aliases)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool IsPlaceholder(SidebarLinkVm link) =>
        link.ExtraCssClass == "nav-group-label-item" ||
        string.IsNullOrWhiteSpace(link.Href) ||
        link.Href == "#";

    private static string NormalizeHref(string href)
    {
        int q = href.IndexOf('?', StringComparison.Ordinal);
        int h = href.IndexOf('#', StringComparison.Ordinal);
        int cut = href.Length;
        if (q >= 0)
        {
            cut = Math.Min(cut, q);
        }

        if (h >= 0)
        {
            cut = Math.Min(cut, h);
        }

        return href[..cut].TrimEnd('/');
    }

    private static string AppendQuery(string href, string key, string value)
    {
        string pathAndQuery;
        string hash = "";
        int hashIdx = href.IndexOf('#', StringComparison.Ordinal);
        if (hashIdx >= 0)
        {
            hash = href[hashIdx..];
            pathAndQuery = href[..hashIdx];
        }
        else
        {
            pathAndQuery = href;
        }

        if (pathAndQuery.Contains(key + "=", StringComparison.OrdinalIgnoreCase))
        {
            return href;
        }

        string sep = pathAndQuery.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return pathAndQuery + sep + Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(value) + hash;
    }

    private static string AppendHash(string href, string hash)
    {
        string cleanHash = hash.TrimStart('#');
        int hashIdx = href.IndexOf('#', StringComparison.Ordinal);
        string baseHref = hashIdx >= 0 ? href[..hashIdx] : href;
        return baseHref + "#" + cleanHash;
    }
}
