// 문제를 볼 수 있게 %LOCALAPPDATA%\Tacked\Tacked.log 에 짧게 남긴다(맥의 ~/Library/Logs/Tacked.log). 1MB 가 넘으면 새로 쓴다.
using System;
using System.IO;

namespace Tacked.App;

static class Log
{
    static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tacked", "Tacked.log");
    static readonly object Gate = new();

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                if (File.Exists(Path) && new FileInfo(Path).Length > 1_000_000) File.Delete(Path);
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
