using System;
using System.IO;

namespace NewDesk.Services.WebCapture;

public static class WebSelectionScriptProvider
{
    private const int MaxScriptBytes = 256 * 1024;

    public static string LoadFixedScript()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "WebCapture", "data-picker.js");
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("网页数据选择脚本缺失。", path);
        if (info.Length > MaxScriptBytes) throw new InvalidDataException("网页数据选择脚本超过安全大小限制。");
        return File.ReadAllText(path);
    }
}
