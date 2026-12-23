using System;
using System.ComponentModel;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;

namespace CharacterRely.Content.ModCharacter;

/// <summary>仅供 TestCharacter 调试，沿用旧配置文件名以保留演示参数。</summary>
public sealed class CharacterBodyConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;

    private int delay = BodyOptions.DefaultDelay;

    [DefaultValue(BodyOptions.DefaultDelay), Range(BodyOptions.MinDelay, BodyOptions.MaxDelay), Increment(1), Slider]
    public int FollowDelayFrames
    {
        get => delay;
        set => delay = Math.Clamp(value, BodyOptions.MinDelay, BodyOptions.MaxDelay);
    }

    [DefaultValue(true)]
    public bool EnableBodySwitch { get; set; } = true;

    [DefaultValue(true)]
    public bool EnableReplayAttacks { get; set; } = true;

    [DefaultValue(true)]
    public bool EnableDemoTransformation { get; set; } = true;

    public override void OnChanged()
    {
        if (Main.gameMenu || Main.netMode != NetmodeID.SinglePlayer || Main.LocalPlayer?.active != true) return;
        foreach (var component in Main.LocalPlayer.ModPlayers)
            if (component is TestCharacter demo && demo.IsSelected && demo.Bodies != null)
                demo.ApplyDemoConfig(this);
    }
}
