using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace RadaTik.Routing;

/// <summary>
/// مسارات networkManager لا تحمل area في القالب، لذلك التوليد الافتراضي يحوّل روابط الموظف إلى واجهة المدير.
/// عند غياب area الصريحة نُبقي الرابط داخل منطقة الطلب الحالية.
/// </summary>
public sealed class TenantAreaLinkGenerator : LinkGenerator
{
    private static readonly HashSet<string> TenantAreas = new(StringComparer.OrdinalIgnoreCase)
    {
        "CompanyAdmin",
        "CompanyEmployee"
    };

    private readonly LinkGenerator _inner;

    public TenantAreaLinkGenerator(LinkGenerator inner)
    {
        _inner = inner;
    }

    public override string? GetPathByAddress<TAddress>(
        HttpContext httpContext,
        TAddress address,
        RouteValueDictionary values,
        RouteValueDictionary? ambientValues = null,
        PathString? pathBase = null,
        FragmentString fragment = default,
        LinkOptions? options = null)
    {
        return _inner.GetPathByAddress(
            httpContext,
            address,
            WithTenantArea(httpContext, address, values, ambientValues),
            ambientValues,
            pathBase,
            fragment,
            options);
    }

    public override string? GetPathByAddress<TAddress>(
        TAddress address,
        RouteValueDictionary values,
        PathString pathBase = default,
        FragmentString fragment = default,
        LinkOptions? options = null)
    {
        return _inner.GetPathByAddress(address, values, pathBase, fragment, options);
    }

    public override string? GetUriByAddress<TAddress>(
        HttpContext httpContext,
        TAddress address,
        RouteValueDictionary values,
        RouteValueDictionary? ambientValues = null,
        string? scheme = null,
        HostString? host = null,
        PathString? pathBase = null,
        FragmentString fragment = default,
        LinkOptions? options = null)
    {
        return _inner.GetUriByAddress(
            httpContext,
            address,
            WithTenantArea(httpContext, address, values, ambientValues),
            ambientValues,
            scheme,
            host,
            pathBase,
            fragment,
            options);
    }

    public override string? GetUriByAddress<TAddress>(
        TAddress address,
        RouteValueDictionary values,
        string scheme,
        HostString host,
        PathString pathBase = default,
        FragmentString fragment = default,
        LinkOptions? options = null)
    {
        return _inner.GetUriByAddress(address, values, scheme, host, pathBase, fragment, options);
    }

    private static RouteValueDictionary WithTenantArea<TAddress>(
        HttpContext httpContext,
        TAddress address,
        RouteValueDictionary values,
        RouteValueDictionary? ambientValues)
    {
        if (address is RouteValuesAddress routeAddress && !string.IsNullOrEmpty(routeAddress.RouteName))
        {
            return values;
        }

        if (values.ContainsKey("area") || values.ContainsKey("page"))
        {
            return values;
        }

        string? area = ReadArea(ambientValues) ?? ReadArea(httpContext.Request.RouteValues);
        if (area == null || !TenantAreas.Contains(area))
        {
            return values;
        }

        RouteValueDictionary copy = new(values)
        {
            ["area"] = area
        };
        return copy;
    }

    private static string? ReadArea(RouteValueDictionary? values)
    {
        if (values != null && values.TryGetValue("area", out object? area) && area != null)
        {
            string text = area.ToString() ?? "";
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        return null;
    }
}
