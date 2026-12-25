# إعداد مرسل استعادة كلمة المرور (Gmail)

التطبيق يرسل رموز الاستعادة عبر SMTP من إعدادات `EmailSettings`.

## 1) إعداد حساب Google

1. سجّل الدخول إلى `Radatik17@gmail.com`.
2. فعّل **التحقق بخطوتين**.
3. أنشئ **App Password** من: https://myaccount.google.com/apppasswords
4. اختر تطبيقًا مثل «Mail» والجهاز «Other» باسم `RadaTik`.
5. انسخ كلمة المرور المكوّنة من 16 حرفًا.

## 2) إعداد السيرفر (إنتاج)

يفضّل عدم حفظ كلمة المرور داخل ملف منشور. على السيرفر:

```bash
# مثال Docker / بيئة Linux
export EmailSettings__Password='xxxx xxxx xxxx xxxx'
```

أو في `appsettings.Production.json` على السيرفر فقط:

```json
"EmailSettings": {
  "SmtpHost": "smtp.gmail.com",
  "SmtpPort": "587",
  "EnableSsl": "true",
  "UserName": "Radatik17@gmail.com",
  "Password": "xxxx xxxx xxxx xxxx",
  "FromEmail": "Radatik17@gmail.com",
  "FromName": "RadaTik"
}
```

القيم الافتراضية في المستودع تضبط المرسل إلى `Radatik17@gmail.com` مع `Password` فارغ.

## 3) التحقق

1. افتح `/Account/forgotPassword`.
2. أدخل حسابًا له بريد مسجّل في النظام.
3. اختر «عبر البريد الإلكتروني».
4. تأكد من وصول الرسالة ورمز 6 أرقام (صالح 15 دقيقة).

إن فشل الإرسال على الإنتاج، راجع سجلات التطبيق لأخطاء SMTP (مصادقة / App Password / حظر المنفذ 587).
