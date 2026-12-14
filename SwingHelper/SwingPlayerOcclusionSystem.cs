using System.Collections.Generic;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Graphics;
using Terraria.Graphics.Renderers;
using Terraria.ModLoader;

namespace CharacterRely.SwingHelper;

/// <summary>在实际角色本体之前绘制负 Z 刀身；不依赖可能被隐藏的头发/盔甲层。</summary>
[Autoload(false)]
internal sealed class SwingPlayerOcclusionSystem : ModSystem
{
    private static readonly Dictionary<SwingHelper, uint> blades = new();
    private static readonly List<SwingHelper> expired = new();
    internal static ulong DrawFrame { get; private set; }

    public override void Load()
    {
        if (Main.dedServ) return;
        Main.OnPreDraw += BeginDrawFrame;
        On_LegacyPlayerRenderer.DrawPlayerFull += DrawVanillaPlayer;
    }

    public override void Unload()
    {
        if (!Main.dedServ)
        {
            Main.OnPreDraw -= BeginDrawFrame;
            On_LegacyPlayerRenderer.DrawPlayerFull -= DrawVanillaPlayer;
            Main.QueueMainThreadAction(SwingBladeRenderer.Unload);
        }
        blades.Clear();
        expired.Clear();
        DrawFrame = 0;
    }

    // AI 只登记实例。屏幕坐标、裁剪和绘制全部在绘制帧计算，暂停重绘也不会丢掉后半截。
    internal static void Register(SwingHelper helper)
    {
        if (!Main.dedServ && helper.player != null && helper.proj != null)
            blades[helper] = Main.GameUpdateCount;
    }

    private static void BeginDrawFrame(GameTime gameTime)
    {
        DrawFrame++;
        expired.Clear();
        foreach (var pair in blades)
        {
            SwingHelper helper = pair.Key;
            if (Main.gameMenu || !helper.player.active || helper.player.dead || !helper.proj.active
                || unchecked(Main.GameUpdateCount - pair.Value) > 1u)
                expired.Add(helper);
        }
        foreach (SwingHelper helper in expired)
            blades.Remove(helper);
    }

    /// <summary>先于普通弹幕阶段提交后段，避免第一次 PreDraw 触发完整刀身兜底。</summary>
    public override void PostDrawTiles()
    {
        if (Main.dedServ || Main.gameMenu) return;
        // 原版顺序是 PostDrawTiles → 普通弹幕 → 玩家本体/手持弹幕。
        // Spine 的入口仍会在它自己的本体之前调用 DrawBehindPlayer，帧标记负责去重。
        foreach (SwingHelper helper in blades.Keys)
        {
            if (helper.player.active && !helper.player.dead && helper.proj.active)
                helper.DrawBehindPlayerBlade(Main.GameViewMatrix.TransformationMatrix, DrawFrame);
        }
    }

    private static void DrawVanillaPlayer(On_LegacyPlayerRenderer.orig_DrawPlayerFull orig,
        LegacyPlayerRenderer self, Camera camera, Player player)
    {
        // Spine 在 CharacterRuntimeSystem 的绘制入口处理，不能等到原版玩家时再画后段。
        if (!Main.gameMenu && player.active && !player.dead
            && (uint)player.whoAmI < Main.maxPlayers && ReferenceEquals(player, Main.player[player.whoAmI]))
        {
            CharacterLib character = player.GetModPlayer<CharacterSelectionPlayer>().SelectedCharacter;
            if (character?.IsDrawEnabled != true)
                DrawBehindPlayer(player, camera.GameViewMatrix.TransformationMatrix);
        }
        orig(self, camera, player);
    }

    /// <summary>调用位置必须在真实角色本体之前；成功绘制后才允许 DrawBlade 裁掉后段。</summary>
    internal static void DrawBehindPlayer(Player player, Matrix view)
    {
        foreach (SwingHelper helper in blades.Keys)
        {
            if (ReferenceEquals(helper.player, player) && helper.proj.active)
                helper.DrawBehindPlayerBlade(view, DrawFrame);
        }
    }
}
