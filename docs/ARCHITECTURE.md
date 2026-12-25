# الهندسة المعمارية — RadaTik

RadaTik تطبيق **ASP.NET Core MVC (.NET 9)** متعدد المستأجرين لإدارة شبكات الإنترنت (MikroTik / PPPoE)، مع بوابات أدوار، ERP خفيف، ومستودع خدمات تطبيقية مسجّلة عبر DI.

---

## الهيكل الفعلي

```text
RadaTik/
├── Domain/                 # قواعد أعمال خالصة (VOs، سياسات، ServiceResult)
│   ├── Common/             # ServiceResult، ApplicationServiceBase
│   ├── ValueObjects/       # MoneyAmount، PhoneNumber، PppoeUsername، …
│   ├── Clients/ Funding/ MikroTik/ Erp/ FaultDiagnosis/ …
├── Services/               # منطق تطبيقي (غالباً I* + تنفيذ)
│   ├── ClientPortal/       # لوحة المشترك، إشعارات، صفحة التجديد
│   ├── Notifications/      # Inbox + NotificationRequestDecision
│   ├── Clients/ MikroTik/ CollectionPoint/ CustomerService/ …
├── Controllers/            # MVC جذر + partials لبعض المتحكمات الكبيرة
├── Areas/                  # عزل حسب الدور/المنتج
│   ├── CompanyAdmin/ CompanyEmployee/ CollectionPoint/
│   ├── ClientPortal/ SystemAdmin/ RadaTik/ SkyBeam/
├── Data/ Models/ Views/ ViewModels/
├── Middleware/ Security/ Hubs/ Helpers/
├── ServiceRegistrationExtensions.cs   # تسجيل DI المركزي (I* → impl)
└── Program.cs
```

الاختبارات: `RadaTik.Tests/` (Domain، Services، Integration عبر `RadaTikWebApplicationFactory`).

---

## الطبقات

| طبقة | موقع | دور |
|------|------|-----|
| Presentation | `Controllers/`، `Areas/*/Controllers/`، `Views/` | HTTP، صلاحيات، نماذج، توجيه Areas |
| Application | `Services/**` بواجهات `I*` | تنسيق DB، MikroTik، محفظة، إشعارات، بوابات |
| Domain | `RadaTik/Domain/**` | سياسات خالصة بلا EF/HTTP (أهلية التجديد، محفظة، رسوم خادم، …) |
| Infrastructure | `Data/`، Identity، tik4net، Background services | Persistence واتصالات خارجية |
| MikroTik sync | `MikroTikSyncOutbox` + `MikroTikSyncBackgroundService` | مهام المزامنة تُحفظ في SQL وتُستعاد بعد إعادة التشغيل |

---

## Dependency Injection

التسجيل في `ServiceRegistrationExtensions` (يُستدعى من `Program.cs`)، وليس تبعثراً عشوائياً في الـ Controllers:

- تسعير متكرر، صيانة، ERP، مستودع، MikroTik provision/catalog
- `IClientPortalNotificationService` / `IClientPortalHomeQueryService` / `IClientPortalRenewalPageService`
- `INotificationRequestDecisionService` (قبول/رفض طلبات من علبة الإشعارات)
- مسارات حرجة أخرى بواجهات `I*` حيث اُستخرجت

النمط المفضل للخدمات الجديدة: واجهة `I*` + تنفيذ Scoped + قواعد حرجة في `Domain`.

---

## Areas والأدوار

| Area | جمهور تقريبي |
|------|----------------|
| `CompanyAdmin` | مدير الشبكة (`/networkManager/...`) |
| `CompanyEmployee` | موظف الشركة |
| `CollectionPoint` | نقطة تحصيل |
| `ClientPortal` | مشترك / بوابة العميل |
| `SystemAdmin` | إدارة المنصة |
| `RadaTik` / `SkyBeam` | صفحات عامة / تسويق |

الصلاحيات: ASP.NET Identity + أدوار (`[Authorize(Roles = ...)]`) + middleware (تجميد شركة، مستأجر شبكة، 2FA).

---

## تدفق نموذجي (تجديد / قرار إشعار)

```text
HTTP → Area/Controller
    → IClientPortal* / INotificationRequestDecisionService
        → Domain rules (RenewalEligibility / WalletAffordability / …)
        → ApplicationDbContext و/أو MikroTik adapters
    → View أو Redirect
```

---

## نقاط تشغيل مهمة

- Health: `GET /health` (`MapHealthChecks`)
- DI مركزي: `ServiceRegistrationExtensions`
- اختبارات التكامل HTTP: `RadaTik.Tests/Infrastructure/RadaTikWebApplicationFactory` + `Integration/*`
- المسار `/app` ملغى ويرجع 404. الواجهة الحية هي Razor.

---

**آخر تحديث:** ديسمبر 2026
