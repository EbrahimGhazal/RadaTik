using Microsoft.AspNetCore.Hosting;
using RadaTik.Helpers;
using RadaTik.Models;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace RadaTik.Services.CustomerService;

public sealed class SocialPostComposerService(IWebHostEnvironment environment) : ISocialPostComposerService
{
    private static readonly SKColor LightInk = new(0x0A, 0x40, 0x66);
    private static readonly SKColor DarkInk = new(0xF4, 0xF8, 0xFF);
    private static readonly SKColor Accent = new(0xD7, 0x83, 0x2E);
    private static readonly SKColor SoftPanelLight = new(10, 64, 102, 28);
    private static readonly SKColor SoftPanelDark = new(244, 248, 255, 28);
    private static readonly SKSamplingOptions SmoothSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    public async Task<SocialPostComposeResult> ComposeAsync(SocialPostComposeRequest request, CancellationToken ct = default)
    {
        string webRoot = environment.WebRootPath
            ?? throw new InvalidOperationException("WebRootPath غير متوفر.");

        (int width, int height, string templateFile) = ResolveTemplate(request.Format, request.Theme);
        string templatePath = Path.Combine(webRoot, "brand", "social", templateFile);
        if (!File.Exists(templatePath))
        {
            using SKBitmap blank = CreateCanvas(
                width,
                height,
                request.Theme == SocialPostTheme.Dark
                    ? new SKColor(0x0A, 0x40, 0x66)
                    : new SKColor(0xF4, 0xF7, 0xFB));
            return await FinishComposeAsync(blank, request, webRoot, width, height, ct);
        }

        using SKBitmap loaded = await SafeRasterImage.LoadAsync(templatePath, ct);
        using SKBitmap canvasBitmap = loaded.Width == width && loaded.Height == height
            ? loaded.Copy()
            : loaded.Resize(new SKImageInfo(width, height), SmoothSampling)
                ?? throw new InvalidOperationException("تعذر تحجيم قالب المنشور.");

        return await FinishComposeAsync(canvasBitmap, request, webRoot, width, height, ct);
    }

    private async Task<SocialPostComposeResult> FinishComposeAsync(
        SKBitmap canvasBitmap,
        SocialPostComposeRequest request,
        string webRoot,
        int width,
        int height,
        CancellationToken ct)
    {
        bool dark = request.Theme == SocialPostTheme.Dark;
        SKColor ink = dark ? DarkInk : LightInk;
        SKColor panel = dark ? SoftPanelDark : SoftPanelLight;

        using LoadedFont fonts = LoadedFont.Open(webRoot);
        float scale = request.Format == SocialPostFormat.Og ? 0.85f
            : request.Format == SocialPostFormat.StoryReel ? 1.1f : 1f;

        using SKFont badgeFont = fonts.CreateFont(28f * scale, bold: true);
        using SKFont headlineFont = fonts.CreateFont(58f * scale, bold: true);
        using SKFont subFont = fonts.CreateFont(28f * scale, bold: false);
        using SKFont lineFont = fonts.CreateFont(26f * scale, bold: false);
        using SKFont footerFont = fonts.CreateFont(24f * scale, bold: false);

        string headline = Truncate(request.Headline.Trim(), 80);
        string company = Truncate(request.CompanyName.Trim(), 60);
        string? sub = string.IsNullOrWhiteSpace(request.Subheadline) ? null : Truncate(request.Subheadline.Trim(), 120);
        string? badge = string.IsNullOrWhiteSpace(request.BadgeText)
            ? DefaultBadge(request.Kind)
            : Truncate(request.BadgeText.Trim(), 40);
        string? footer = string.IsNullOrWhiteSpace(request.FooterNote)
            ? company
            : Truncate(request.FooterNote.Trim(), 120);
        IReadOnlyList<string> bodyLines = request.BodyLines
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => Truncate(l.Trim(), 70))
            .Take(8)
            .ToList();

        float contentTop = height * (request.Format == SocialPostFormat.StoryReel ? 0.34f : 0.28f);
        float contentWidth = width * 0.82f;
        float contentLeft = (width - contentWidth) / 2f;
        float contentRight = contentLeft + contentWidth;
        float cursor = contentTop;

        using SKCanvas canvas = new(canvasBitmap);
        float bandTop = contentTop - 36f * scale;
        float bandHeight = height - bandTop - height * 0.1f;
        using (SKPaint panelPaint = new() { Color = panel, IsAntialias = true, Style = SKPaintStyle.Fill })
        {
            canvas.DrawRect(new SKRect(0, bandTop, width, bandTop + bandHeight), panelPaint);
        }

        if (!string.IsNullOrWhiteSpace(badge))
        {
            cursor += DrawWrappedRtl(canvas, badge, badgeFont, fonts, Accent, contentRight, cursor, contentWidth, 1f);
            cursor += 14f * scale;
        }

        cursor += DrawWrappedRtl(canvas, headline, headlineFont, fonts, ink, contentRight, cursor, contentWidth, 1.12f);
        cursor += 16f * scale;

        if (!string.IsNullOrWhiteSpace(sub))
        {
            cursor += DrawWrappedRtl(canvas, sub, subFont, fonts, Accent, contentRight, cursor, contentWidth, 1.2f);
            cursor += 18f * scale;
        }

        if (bodyLines.Count > 0)
        {
            float listTop = cursor;
            float listPad = 18f * scale;
            float listHeightEstimate = bodyLines.Count * (lineFont.Size * 1.55f) + listPad * 2f;
            SKColor listFill = dark ? new SKColor(8, 28, 48, 140) : new SKColor(255, 255, 255, 170);
            using (SKPaint listPaint = new() { Color = listFill, IsAntialias = true, Style = SKPaintStyle.Fill })
            {
                canvas.DrawRect(
                    new SKRect(contentLeft - 8f, listTop - 8f, contentLeft + contentWidth + 8f, listTop + listHeightEstimate),
                    listPaint);
            }

            cursor = listTop + listPad;
            using SKPaint bulletPaint = new() { Color = ink, IsAntialias = true, Style = SKPaintStyle.Fill };
            float bulletRadius = Math.Max(3f, lineFont.Size * 0.12f);
            float bulletX = contentRight - 8f - bulletRadius;
            float textRight = bulletX - bulletRadius - 10f;
            foreach (string line in bodyLines)
            {
                float lineHeight = DrawWrappedRtl(
                    canvas,
                    line,
                    lineFont,
                    fonts,
                    ink,
                    textRight,
                    cursor,
                    contentWidth - 36f,
                    1f);
                canvas.DrawCircle(bulletX, cursor + lineFont.Size * 0.42f, bulletRadius, bulletPaint);
                cursor += Math.Max(lineFont.Size * 1.55f, lineHeight);
            }

            cursor += listPad;
        }

        if (!string.IsNullOrWhiteSpace(footer))
        {
            cursor += 10f * scale;
            DrawWrappedRtl(canvas, footer, footerFont, fonts, ink, contentRight, cursor, contentWidth, 1f);
        }

        await DrawLogoAsync(canvas, request, webRoot, width, height, ct);

        string relativeDir = Path.Combine("uploads", "social-posts", request.NetworkId.ToString());
        string absDir = Path.Combine(webRoot, relativeDir);
        Directory.CreateDirectory(absDir);
        string fileName = $"{Guid.NewGuid():N}.png";
        string absPath = Path.Combine(absDir, fileName);
        SavePng(canvasBitmap, absPath);

        string relativePath = "/" + Path.Combine(relativeDir, fileName).Replace('\\', '/');
        return new SocialPostComposeResult
        {
            ImageRelativePath = relativePath,
            AbsolutePath = absPath,
            Width = width,
            Height = height
        };
    }

    private static string? DefaultBadge(SocialPostKind kind) =>
        kind switch
        {
            SocialPostKind.PaymentDue => "موعد التسديد",
            SocialPostKind.Greeting => "تهنئة",
            SocialPostKind.Offer => "عرض خاص",
            _ => null
        };

    private static async Task DrawLogoAsync(
        SKCanvas canvas,
        SocialPostComposeRequest request,
        string webRoot,
        int width,
        int height,
        CancellationToken ct)
    {
        string? logoAbs = ResolveLogoAbsolutePath(webRoot, request);
        if (logoAbs == null || !File.Exists(logoAbs))
        {
            return;
        }

        using SKBitmap logo = await SafeRasterImage.LoadAsync(logoAbs, ct);
        int maxW = (int)(width * 0.32f);
        int maxH = (int)(height * 0.14f);
        float fit = Math.Min(maxW / (float)logo.Width, maxH / (float)logo.Height);
        int drawW = Math.Max(1, (int)Math.Round(logo.Width * fit));
        int drawH = Math.Max(1, (int)Math.Round(logo.Height * fit));
        using SKBitmap resized = logo.Resize(new SKImageInfo(drawW, drawH), SmoothSampling)
            ?? throw new InvalidOperationException("تعذر تحجيم الشعار.");

        int pad = (int)(width * 0.05f);
        int x = width - resized.Width - pad;
        int y = pad;
        canvas.DrawBitmap(resized, x, y, SmoothSampling, null);
    }

    private static string? ResolveLogoAbsolutePath(string webRoot, SocialPostComposeRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.NetworkLogoRelativePath))
        {
            string rel = request.NetworkLogoRelativePath.Trim().TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            string full = Path.Combine(webRoot, rel);
            if (File.Exists(full))
            {
                return full;
            }
        }

        string fallback = Path.Combine(
            webRoot,
            "brand",
            "social",
            request.Theme == SocialPostTheme.Dark ? "fallback-logo-dark.png" : "fallback-logo-light.png");
        return File.Exists(fallback) ? fallback : null;
    }

    private static float DrawWrappedRtl(
        SKCanvas canvas,
        string text,
        SKFont font,
        LoadedFont fonts,
        SKColor color,
        float right,
        float top,
        float maxWidth,
        float lineSpacing)
    {
        using SKPaint paint = new() { Color = color, IsAntialias = true };
        SKFontMetrics metrics = font.Metrics;
        float lineHeight = Math.Max(font.Size, metrics.Descent - metrics.Ascent) * lineSpacing;
        IReadOnlyList<string> lines = WrapRtl(text, font, fonts, maxWidth);
        float y = top;
        foreach (string line in lines)
        {
            float baseline = y - metrics.Ascent;
            DrawRunsRtl(canvas, line, font, fonts, paint, right, baseline);
            y += lineHeight;
        }

        return Math.Max(font.Size, y - top);
    }

    private static void DrawRunsRtl(
        SKCanvas canvas,
        string line,
        SKFont font,
        LoadedFont fonts,
        SKPaint paint,
        float right,
        float baseline)
    {
        float cursor = right;
        foreach ((string text, bool latin) in SplitRuns(line, font, fonts))
        {
            SKFont runFont = latin && fonts.LatinFont(font) is SKFont fallback ? fallback : font;
            SKShaper runShaper = latin && fonts.LatinShaper != null ? fonts.LatinShaper : fonts.Shaper;
            canvas.DrawShapedText(runShaper, text, cursor, baseline, SKTextAlign.Right, runFont, paint);
            cursor -= Measure(runShaper, runFont, text);
            if (!ReferenceEquals(runFont, font))
            {
                runFont.Dispose();
            }
        }
    }

    private static IReadOnlyList<string> WrapRtl(string text, SKFont font, LoadedFont fonts, float maxWidth)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<string> lines = [];
        string current = "";
        foreach (string word in words)
        {
            foreach (string piece in BreakLongWord(word, font, fonts, maxWidth))
            {
                string candidate = current.Length == 0 ? piece : current + " " + piece;
                if (current.Length == 0 || MeasureLine(candidate, font, fonts) <= maxWidth)
                {
                    current = candidate;
                    continue;
                }

                lines.Add(current);
                current = piece;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private static IEnumerable<string> BreakLongWord(string word, SKFont font, LoadedFont fonts, float maxWidth)
    {
        if (MeasureLine(word, font, fonts) <= maxWidth)
        {
            yield return word;
            yield break;
        }

        string current = "";
        foreach (char ch in word)
        {
            string candidate = current + ch;
            if (current.Length > 0 && MeasureLine(candidate, font, fonts) > maxWidth)
            {
                yield return current;
                current = ch.ToString();
            }
            else
            {
                current = candidate;
            }
        }

        if (current.Length > 0)
        {
            yield return current;
        }
    }

    private static float MeasureLine(string text, SKFont font, LoadedFont fonts)
    {
        float width = 0f;
        foreach ((string run, bool latin) in SplitRuns(text, font, fonts))
        {
            SKFont runFont = latin && fonts.LatinFont(font) is SKFont fallback ? fallback : font;
            SKShaper runShaper = latin && fonts.LatinShaper != null ? fonts.LatinShaper : fonts.Shaper;
            width += Measure(runShaper, runFont, run);
            if (!ReferenceEquals(runFont, font))
            {
                runFont.Dispose();
            }
        }

        return width;
    }

    private static IEnumerable<(string Text, bool Latin)> SplitRuns(string text, SKFont font, LoadedFont fonts)
    {
        if (fonts.LatinShaper == null || font.ContainsGlyphs(text))
        {
            yield return (text, false);
            yield break;
        }

        var buffer = new System.Text.StringBuilder();
        bool? latin = null;
        foreach (char ch in text)
        {
            bool useLatin = !font.ContainsGlyph(ch) && fonts.LatinContains(ch);
            if (latin == null)
            {
                latin = useLatin;
            }
            else if (latin != useLatin)
            {
                yield return (buffer.ToString(), latin.Value);
                buffer.Clear();
                latin = useLatin;
            }

            buffer.Append(ch);
        }

        if (buffer.Length > 0)
        {
            yield return (buffer.ToString(), latin ?? false);
        }
    }

    private static float Measure(SKShaper shaper, SKFont font, string text) =>
        string.IsNullOrEmpty(text) ? 0f : shaper.Shape(text, font).Width;

    private static SKBitmap CreateCanvas(int width, int height, SKColor background)
    {
        SKBitmap bitmap = new(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        bitmap.Erase(background);
        return bitmap;
    }

    private static void SavePng(SKBitmap bitmap, string path)
    {
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException("تعذر حفظ صورة المنشور.");
        using FileStream stream = File.Create(path);
        data.SaveTo(stream);
    }

    private static (int Width, int Height, string FileName) ResolveTemplate(SocialPostFormat format, SocialPostTheme theme)
    {
        string tone = theme == SocialPostTheme.Dark ? "dark" : "light";
        return format switch
        {
            SocialPostFormat.StoryReel => (1080, 1920, $"story-1080x1920-{tone}.png"),
            SocialPostFormat.Og => (1200, 630, $"og-1200x630-{tone}.png"),
            _ => (1080, 1080, $"square-1080-{tone}.png")
        };
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..(max - 1)] + "…";

    private sealed class LoadedFont : IDisposable
    {
        private readonly SKTypeface? _latinTypeface;

        private LoadedFont(SKTypeface typeface, SKTypeface? latinTypeface)
        {
            Typeface = typeface;
            Shaper = new SKShaper(typeface);
            _latinTypeface = latinTypeface;
            LatinShaper = latinTypeface == null ? null : new SKShaper(latinTypeface);
        }

        public SKTypeface Typeface { get; }
        public SKShaper Shaper { get; }
        public SKShaper? LatinShaper { get; }

        public static LoadedFont Open(string webRoot)
        {
            string fontPath = Path.Combine(webRoot, "fonts", "NotoSansArabic-Regular.ttf");
            SKTypeface? typeface = File.Exists(fontPath) ? SKTypeface.FromFile(fontPath) : null;
            typeface ??= SKTypeface.FromFamilyName("Segoe UI")
                ?? SKTypeface.FromFamilyName("Arial")
                ?? SKTypeface.Default;
            return new LoadedFont(typeface, OpenLatinFallback());
        }

        public SKFont CreateFont(float size, bool bold) =>
            new(Typeface, size) { Embolden = bold, Subpixel = true };

        public SKFont? LatinFont(SKFont sample) =>
            _latinTypeface == null
                ? null
                : new SKFont(_latinTypeface, sample.Size) { Embolden = sample.Embolden, Subpixel = true };

        public bool LatinContains(char ch)
        {
            if (_latinTypeface == null)
            {
                return false;
            }

            using SKFont font = new(_latinTypeface, 12f);
            return font.ContainsGlyph(ch);
        }

        public void Dispose()
        {
            Shaper.Dispose();
            LatinShaper?.Dispose();
            Typeface.Dispose();
            _latinTypeface?.Dispose();
        }

        private static SKTypeface? OpenLatinFallback()
        {
            string[] candidates =
            [
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf")
            ];

            foreach (string path in candidates)
            {
                if (File.Exists(path))
                {
                    return SKTypeface.FromFile(path);
                }
            }

            return null;
        }
    }
}
