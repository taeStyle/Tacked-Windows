// 4단계 글자 추출(맥 OCR.swift). Windows 에 들어 있는 글자 인식(Windows.Media.Ocr)을 쓴다. 네트워크는 쓰지 않는다.
// 한국어 인식이 깔려 있으면 한국어로, 없으면 영어(또는 사용자 언어)로 읽고 한국어를 추가하는 법을 알린다.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tacked.Core;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Bitmap = System.Drawing.Bitmap;

namespace Tacked.App;

static class Ocr
{
    static bool warnedNoKorean;

    /// 그림의 글자를 읽어 클립보드에 올리고 한 줄로 알린다. 그림은 여기서 정리한다.
    public static async void Run(Bitmap img)
    {
        Hud.Show(OcrText.Reading, 10);
        string? text = null;
        bool noKorean = false;
        try
        {
            byte[] png;
            using (img)
            using (var ms = new MemoryStream())
            {
                img.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                png = ms.ToArray();
            }
            (text, noKorean) = await Task.Run(() => Read(png));
        }
        catch (Exception e)
        {
            Log.Write("ocr failed: " + e.Message);
            Hud.Show(OcrText.Failed);
            return;
        }
        Log.Write($"ocr {text.Length} chars");
        if (text.Length == 0) Hud.Show(OcrText.NoText);
        else
        {
            try
            {
                Output.CopyText(text);
                Hud.Show(OcrText.Copied(text.Length));
            }
            catch (Exception e)
            {
                Log.Write("ocr copy failed: " + e.Message);
                Hud.Show(OcrText.Failed);
            }
        }
        if (noKorean && !warnedNoKorean)
        {
            warnedNoKorean = true;
            App.Current.Notify("Tacked", OcrText.NoKorean);
        }
    }

    static async Task<(string Text, bool NoKorean)> Read(byte[] png)
    {
        var (engine, noKorean) = Engine();
        if (engine == null) throw new InvalidOperationException("no OCR language");
        using var stream = new MemoryStream(png).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        uint w = decoder.PixelWidth, h = decoder.PixelHeight;
        // 작은 글자는 키우면 더 잘 읽는다
        double k = 1;
        if (Math.Max(w, h) < 1500 && Math.Max(w, h) * 2 <= OcrEngine.MaxImageDimension) k = 2;
        else if (Math.Max(w, h) > OcrEngine.MaxImageDimension) k = (double)OcrEngine.MaxImageDimension / Math.Max(w, h);
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(w * k)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(h * k)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var result = await engine.RecognizeAsync(bitmap);
        var sb = new StringBuilder();
        foreach (var line in result.Lines)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(line.Text);
        }
        return (sb.ToString().Trim(), noKorean);
    }

    static (OcrEngine? Engine, bool NoKorean) Engine()
    {
        var ko = new Language("ko");
        if (OcrEngine.IsLanguageSupported(ko)) return (OcrEngine.TryCreateFromLanguage(ko), false);
        var en = new Language("en-US");
        var engine = OcrEngine.IsLanguageSupported(en) ? OcrEngine.TryCreateFromLanguage(en) : OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null && OcrEngine.AvailableRecognizerLanguages.FirstOrDefault() is { } any) engine = OcrEngine.TryCreateFromLanguage(any);
        return (engine, true);
    }
}
