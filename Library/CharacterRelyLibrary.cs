using System;
using System.IO;
using CharacterRely.Animation;
using CharacterRely.Content.ModCharacter;
using CharacterRely.Content.SkillSystem;
using CharacterRely.SwingHelper;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace CharacterRely;

/// <summary>共享库入口。由使用本库的模组负责初始化，并转交本库的数据包。</summary>
public static class CharacterRelyLibrary
{
    /// <summary>默认占用的外层数据包编号；宿主已使用此编号时，可在 Initialize 中指定其他编号。</summary>
    public const byte DefaultPacketId = 250;

    /// <summary>承载本库系统、按键和数据包的模组。</summary>
    public static Mod Host { get; private set; }

    /// <summary>当前约定的外层数据包编号。</summary>
    public static byte PacketId { get; private set; } = DefaultPacketId;

    /// <summary>
    /// 在 Mod.Load 中调用。首个宿主注册公共系统，引用同一份库的角色模组不再重复注册。
    /// 模型仍从角色所属模组加载，渲染着色器和默认界面文本随本模组源码编译。
    /// </summary>
    /// <param name="host">使用本库的模组。</param>
    /// <param name="packetId">宿主预留给本库的外层数据包编号。</param>
    public static void Initialize(Mod host, byte packetId = DefaultPacketId)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (Host != null)
        {
            if (PacketId != packetId)
                throw new InvalidOperationException("共享角色库的模组必须使用相同的数据包编号。");
            return;
        }

        Host = host;
        PacketId = packetId;
        // 这些类型关闭自动扫描，由入口统一注册，避免宿主重复添加。
        // 生命周期组件先注册，使逆序卸载时在其他组件解除钩子之后释放共享资源。
        host.AddContent(new CharacterRuntimeSystem());
        host.AddContent(new CharacterPixelRenderSystem());
        host.AddContent(new CharacterSelectionPlayer());
        host.AddContent(new ModifyScreenPosPlayer());
        host.AddContent(new SwingPlayerOcclusionSystem());
        host.AddContent(new PlayerAfterimageDrawPlayer());
        host.AddContent(new SkillInputPlayer());
        host.AddContent(new SkillKeybindSystem());
        host.AddContent(new CharacterHeldItemDrawSystem());
        host.AddContent(new CharacterPreviewSystem());
        host.AddContent(new CharacterSelectionUISystem());
        host.AddContent(new SkillBarSystem());
    }

    /// <summary>
    /// 宿主 HandlePacket 读出外层编号并确认等于 PacketId 后调用。
    /// 本方法读取本库内部消息；服务器验证玩家身份后转发角色选择。
    /// </summary>
    public static void HandlePacket(BinaryReader reader, int whoAmI)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (Host == null) throw new InvalidOperationException("请先在 Mod.Load 中调用 CharacterRelyLibrary.Initialize(this)。");
        byte message = reader.ReadByte();
        if (message == CharacterLib.LoadoutMessage)
        {
            if (Main.netMode == NetmodeID.Server && (uint)whoAmI < Main.maxPlayers)
                Main.player[whoAmI].GetModPlayer<CharacterSelectionPlayer>().SelectedCharacter?.ReceiveSkillLoadout(reader);
            return;
        }
        if (message != CharacterSelectionPlayer.SyncMessage) return;
        int playerIndex = reader.ReadByte();
        string id = reader.ReadString();
        if ((uint)playerIndex >= Main.maxPlayers) return;
        if (Main.netMode == NetmodeID.Server)
        {
            if (whoAmI != playerIndex) return;
            Player player = Main.player[playerIndex];
            var selection = player.GetModPlayer<CharacterSelectionPlayer>();
            selection.ApplySynchronizedSelection(id);
            CharacterSelectionPlayer.SendSelection(playerIndex, selection.SelectedCharacterId, -1, whoAmI);
        }
        else if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            Main.player[playerIndex].GetModPlayer<CharacterSelectionPlayer>().ApplySynchronizedSelection(id);
        }
    }

    /// <summary>由生命周期组件自动调用，宿主无需再写 Unload 转发。</summary>
    internal static void Unload()
    {
        CharacterRegistry.Clear();
        SpineAsset.UnloadAll();
        global::CharacterRely.SwingHelper.SwingHelper.Unload();
        Host = null;
        PacketId = DefaultPacketId;
    }
}

/// <summary>本库的通用角色绘制和卸载入口，不包含测试角色或示例技能。</summary>
[Autoload(false)]
internal sealed class CharacterRuntimeSystem : ModSystem
{
    /// <summary>在世界绘制阶段绘制所有活动玩家当前选择的角色。</summary>
    public override void PostDrawTiles()
    {
        if (Main.dedServ || Main.gameMenu) return;
        foreach (Player player in Main.player)
        {
            if (player == null || !player.active || player.dead) continue;
            CharacterLib character = player.GetModPlayer<CharacterSelectionPlayer>().SelectedCharacter;
            if (character?.IsDrawEnabled == true)
            {
                SwingPlayerOcclusionSystem.DrawBehindPlayer(player, Main.GameViewMatrix.TransformationMatrix);
                character.DrawCharacter(Main.instance.GraphicsDevice);
            }
        }
    }

    public override void OnWorldUnload()
    {
        // 同一玩家对象可能跨世界重用。不要携带旧世界的待命位置和未释放攻击。
        foreach (Player player in Main.player)
            if (player?.active == true)
                foreach (var part in player.ModPlayers)
                    if (part is CharacterLib character && character.Bodies != null) character.DisableBodies();
    }

    /// <summary>宿主卸载时统一清理本库的注册信息和共享模型。</summary>
    public override void Unload() => CharacterRelyLibrary.Unload();
}
