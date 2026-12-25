# RadaTik

منصة إدارة مزوّد خدمة الإنترنت. الواجهة الحية هي ASP.NET Core MVC وRazor، وقاعدة البيانات SQL Server.

## الأدوار

- **SystemAdministrator**: مدير النظام
- **SystemEmployee**: موظف النظام
- **NetworkAdministrator**: مدير الشركة، المسارات تحت `/networkManager`
- **CompanyEmployee**: موظف الشركة، المسارات تحت `/employee`
- **CollectionPoint**: نقطة التحصيل، المسارات تحت `/collectionPoint`
- **Client**: بوابة المشترك، المسارات تحت `/clientPortal`
- **RegulatoryViewer**: الهيئة الناظمة، قراءة فقط ضمن سياسة الإفصاح

تطبيقات الهاتف تفتح واجهات Razor نفسها، وليست واجهة منفصلة.

## التشغيل المحلي

المتطلبات:

- .NET 9 SDK
- SQL Server
- Node غير مطلوب لتشغيل الواجهة الحية

حدّث سلسلة الاتصال في `RadaTik/appsettings.json` ثم:

```bash
dotnet restore RadaTik/RadaTik.csproj
dotnet run --project RadaTik/RadaTik.csproj
```

الدخول: `/Account/login`

فحص الصحة: `/health` يرجع `Healthy` إذا كان التطبيق متصلاً بـ SQL Server، و`Unhealthy` إذا تعذّر الاتصال. الرد لا يتضمن تفاصيل الاتصال.

## الاختبارات

```bash
dotnet test RadaTik.Tests/RadaTik.Tests.csproj
```

معظم الاختبارات تستخدم EF InMemory. اختبارات عزل الشركات على SQL Server تستخدم قاعدة محلية منفصلة باسم `RadaTikPhase4SqlTests` على `Server=.`، ولا تستخدم قاعدة الإنتاج.

## النشر

الإنتاج يعمل عبر Docker على المسار `/opt/radatik`. ابنِ صورة التطبيق من `Dockerfile` ثم أعد تشغيل خدمة `app`.

منفذ SQL مربوط على الجهاز المحلي فقط، والتطبيق يتصل بحساب التطبيق لا بحساب إدارة SQL. ملفات الإيصالات وصور الهوية لا تُحفظ في Git ولا تدخل صورة البناء.

المسار `/app` أُلغي ويرجع 404. لا تعتمد حزمة الإصدار على بناء React.

`RadaTik/publish-iis` مخرجات نشر محلية وليست مصدر التشغيل، وهي خارج تتبع Git.

## التوثيق

- [دليل التثبيت](docs/INSTALLATION.md)
- [التوثيق الشامل](docs/DOCUMENTATION.md)
- [قائمة جاهزية الإنتاج](docs/PRODUCTION_READY_CHECKLIST_AR.md)
