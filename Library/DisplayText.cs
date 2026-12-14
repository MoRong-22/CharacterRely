using System;
using Terraria.Localization;

namespace CharacterRely;

/// <summary>角色和技能资料可传普通文本或 {$Mods.ModName.Path}；在显示时按当前语言取值。</summary>
internal readonly struct DisplayText
{
    private readonly string text;
    private readonly bool isKey;

    internal DisplayText(string value)
    {
        isKey = value.StartsWith("{$Mods.", StringComparison.Ordinal) && value.EndsWith('}');
        text = isKey ? value[2..^1] : value;
    }

    internal string Value => isKey ? Language.GetTextValue(text) : text;
}
