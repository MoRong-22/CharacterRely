using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace CharacterRely.Content.ModCharacter;

/// <summary>玩家本机的角色显示偏好，修改后即时生效，不参与服务器同步。</summary>
public sealed class CharacterClientConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;

    /// <summary>启用角色像素化及配套外描边；关闭后使用原始 Spine 绘制。</summary>
    [DefaultValue(true)]
    public bool EnablePixelRendering { get; set; } = true;
}
