using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Middleware;
using RadaTik.Services;
using RadaTik.Services.Auth;
using RadaTik.ViewModels.Account;
using RadaTik.ViewModels.CollectionPoints;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;

namespace RadaTik.Controllers
{
    public partial class AccountController
    {
        private string? BindNativeApp(string? app, string? returnUrl)
        {
            string? detected = NativeAppContext.Normalize(app) ?? NativeAppContext.Detect(Request, returnUrl);
            if (detected != null)
            {
                NativeAppContext.ApplyCookie(Response, NativeAppContext.CreateCookieOptions(Request), detected);
            }

            ViewData["NativeApp"] = detected;
            ViewData["NativeAppTitle"] = NativeAppContext.DisplayName(detected);
            return detected;
        }

        private IActionResult RedirectToLocal(string? returnUrl)
        {
            if (Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            return RedirectToAction("Index", "Home");
        }

        private static string ExtractValue(string? source, string label)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(label))
            {
                return string.Empty;
            }

            int idx = source.IndexOf(label, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return string.Empty;
            }

            string value = source[(idx + label.Length)..].Trim();
            int lineBreak = value.IndexOfAny(new[] { '\r', '\n' });
            if (lineBreak >= 0)
            {
                value = value[..lineBreak].Trim();
            }

            return value;
        }

        private async Task<bool> SendPasswordResetCodeEmailAsync(string toEmail, string verificationCode)
        {
            string? host = _configuration["EmailSettings:SmtpHost"];
            string? fromEmail = _configuration["EmailSettings:FromEmail"];

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(fromEmail))
            {
                _logger.LogWarning("EmailSettings are missing. SMTP host or from email is not configured.");
                return false;
            }

            int port = int.TryParse(_configuration["EmailSettings:SmtpPort"], out int p) ? p : 587;
            bool enableSsl = !string.Equals(_configuration["EmailSettings:EnableSsl"], "false", StringComparison.OrdinalIgnoreCase);
            string? userName = _configuration["EmailSettings:UserName"];
            string? password = _configuration["EmailSettings:Password"];
            string fromName = _configuration["EmailSettings:FromName"] ?? "RadaTik";

            try
            {
                using MailMessage message = new MailMessage
                {
                    From = new MailAddress(fromEmail, fromName),
                    Subject = "رمز التحقق لإعادة تعيين كلمة المرور — RadaTik",
                    Body = $@"
                        <div style='font-family:Tahoma,Arial,sans-serif;direction:rtl;text-align:right'>
                            <h3 style='margin:0 0 12px'>استعادة كلمة المرور</h3>
                            <p>رمز التحقق الخاص بك هو:</p>
                            <div style='font-size:28px;font-weight:700;letter-spacing:2px;background:#f3f6fb;padding:10px 14px;border-radius:8px;display:inline-block'>
                                {WebUtility.HtmlEncode(verificationCode)}
                            </div>
                            <p style='margin-top:12px;color:#666'>الرمز صالح لمدة 15 دقيقة. إذا لم تطلب ذلك فتجاهل الرسالة.</p>
                        </div>",
                    IsBodyHtml = true
                };
                message.To.Add(toEmail);

                using SmtpClient client = new SmtpClient(host, port)
                {
                    EnableSsl = enableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false
                };

                if (!string.IsNullOrWhiteSpace(userName))
                {
                    client.Credentials = new NetworkCredential(userName, password ?? string.Empty);
                }

                await client.SendMailAsync(message);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}", toEmail);
                return false;
            }
        }
    }
}
