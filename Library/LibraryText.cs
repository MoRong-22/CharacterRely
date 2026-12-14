using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Terraria.Localization;
using Terraria.ModLoader;

namespace CharacterRely;

/// <summary>读取本模组的中英文文本，宿主可通过自己的本地化文件覆盖。</summary>
internal static class LibraryText
{
    private static readonly Dictionary<string, string> english = Load("en-US");
    private static readonly Dictionary<string, string> chinese = Load("zh-Hans");

    private static Dictionary<string, string> Load(string culture)
    {
        using var stream = typeof(LibraryText).Assembly.GetManifestResourceStream("CharacterRely." + culture + ".json")
            // 游戏内构建不读取 csproj 的 EmbeddedResource，改从 tmod 资源读取同一份 JSON。
            ?? new MemoryStream(ModContent.GetInstance<global::CharacterRely.CharacterRely>()
                .GetFileBytes("Library/Localization/" + culture + ".json"), writable: false);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
    }

    /// <summary>优先读取 Mods.宿主名.CharacterRely.后缀，否则按当前游戏语言使用内嵌文本。</summary>
    internal static string Get(string suffix, params object[] args)
    {
        string key = "Mods." + CharacterRelyLibrary.Host.Name + ".CharacterRely." + suffix;
        if (Language.Exists(key)) return Language.GetTextValue(key, args);
        var texts = Language.ActiveCulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? chinese : english;
        if (!texts.TryGetValue(suffix, out string text) && !english.TryGetValue(suffix, out text)) text = suffix;
        return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
    }
}
