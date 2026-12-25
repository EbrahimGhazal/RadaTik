using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.Services.PricingPreview;
using RadaTik.Services;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.SectorRadio;
using RadaTik.ViewModels.Sector;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace RadaTik.Controllers
{

    public partial class SectorController
    {

        private static string DetectSectorFamily(string? sectorName)
        {
            string value = (sectorName ?? string.Empty).ToLowerInvariant();
            if (value.Contains("90"))
            {
                return "Sector 90";
            }

            if (value.Contains("120"))
            {
                return "Sector 120";
            }

            if (value.Contains("litebeam"))
            {
                return "LiteBeam 5AC Gen2";
            }

            return "غير مصنف";
        }
    }
}
