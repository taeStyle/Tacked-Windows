// 찍은 그림을 설정대로 복사하고 저장한다(맥 Capture.swift 의 Output).
// 시험할 때: TACKED_OUT=폴더 를 주면 그 폴더에만 저장하고, 복사는 클립보드 대신 그 폴더의 clipboard.png 로 쓴다.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Tacked.Core;
using CoreFormat = Tacked.Core.ImageFormat;

namespace Tacked.App;

static class Output
{
    public static readonly string? TestFolder = Environment.GetEnvironmentVariable("TACKED_OUT") is { Length: > 0 } f ? f : null;

    public static string? LastFile { get; private set; }

    /// 설정("영역을 고르면")대로 내보내고 사용자에게 보일 한 줄을 돌려준다.
    public static string Deliver(Bitmap img, AppSettings s)
    {
        var (copy, save) = CaptureMath.Delivery(s.After);
        return Deliver(img, s, copy, save);
    }

    public static string Deliver(Bitmap img, AppSettings s, bool copy, bool save)
    {
        Log.Write($"captured {img.Width}x{img.Height} copy={copy} save={save}");
        bool copied = false, copyFailed = false;
        bool? saved = null;
        if (copy)
        {
            try { Copy(img); copied = true; }
            catch (Exception e) { copyFailed = true; Log.Write("copy failed: " + e.Message); }
        }
        if (save)
        {
            try
            {
                var folder = TestFolder ?? s.SaveFolder;
                Directory.CreateDirectory(folder);
                var path = CaptureMath.UniquePath(folder, CaptureMath.FileName(s.Format, DateTime.Now), File.Exists);
                Write(img, path, s.Format);
                LastFile = path;
                saved = true;
                Log.Write("saved " + Path.GetFileName(path));
            }
            catch (Exception e) { saved = false; Log.Write("save failed: " + e.Message); }
        }
        return CaptureText.Delivered(img.Width, img.Height, copied, saved, copyFailed);
    }

    /// 영역을 고르자마자 편집 전 그림을 복사해 둔다. 잘 되면 조용히 넘어가고, 안 되면 한 줄로 알린다.
    public static void CopyOriginal(Bitmap img)
    {
        try { Copy(img); Log.Write($"auto copied {img.Width}x{img.Height}"); }
        catch (Exception e)
        {
            Log.Write("auto copy failed: " + e.Message);
            Hud.Show(CaptureText.Delivered(img.Width, img.Height, false, null, copyFailed: true));
        }
    }

    /// 클립보드에 비트맵과 PNG 를 함께 올린다. PNG 를 읽는 앱(브라우저, 오피스)은 그쪽을 쓴다.
    static void Copy(Bitmap img)
    {
        if (TestFolder != null)
        {
            Directory.CreateDirectory(TestFolder);
            Write(img, Path.Combine(TestFolder, "clipboard.png"), CoreFormat.Png);
            return;
        }
        var png = new MemoryStream();
        img.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        var data = new System.Windows.Forms.DataObject();
        data.SetData(System.Windows.Forms.DataFormats.Bitmap, true, img);
        data.SetData("PNG", false, png);
        System.Windows.Forms.Clipboard.SetDataObject(data, true, 5, 100);
    }

    /// 글자를 클립보드에 올린다. 시험할 때는 그 폴더의 ocr.txt 로 쓴다.
    public static void CopyText(string text)
    {
        if (TestFolder != null)
        {
            Directory.CreateDirectory(TestFolder);
            File.WriteAllText(Path.Combine(TestFolder, "ocr.txt"), text);
            return;
        }
        System.Windows.Forms.Clipboard.SetDataObject(text, true, 5, 100);
    }

    static void Write(Bitmap img, string path, CoreFormat f)
    {
        if (f == CoreFormat.Png) { img.Save(path, System.Drawing.Imaging.ImageFormat.Png); return; }
        var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
        using var p = new EncoderParameters(1);
        p.Param[0] = new EncoderParameter(Encoder.Quality, 90L);
        img.Save(path, jpeg, p);
    }
}
