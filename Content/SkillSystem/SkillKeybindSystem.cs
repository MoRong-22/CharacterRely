using System;
using System.Collections.Generic;
using CharacterRely.Content.ModCharacter;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.Localization;

namespace CharacterRely.Content.SkillSystem;

/// <summary>技能槽的通用按键。绑定槽位而非技能 ID，切换角色后沿用玩家设置的键位。</summary>
[Autoload(false)]
public sealed class SkillKeybindSystem : ModSystem
{
    /// <summary>技能栏和按键统一使用四个装配槽；注册的可选技能数量不限。</summary>
    public const int SlotCount = 4;

    /// <summary>四个技能槽，默认 Z、X、C、V；UI 显示玩家实际设置的键位。</summary>
    public static IReadOnlyList<ModKeybind> SlotKeys { get; private set; } = Array.Empty<ModKeybind>();

    internal static ModKeybind SoulForm { get; private set; }
    internal static ModKeybind SwitchBody { get; private set; }

    /// <summary>注册可在游戏控制菜单中修改的按键。</summary>
    public override void Load()
    {
        if (Main.dedServ) return;
        SoulForm = KeybindLoader.RegisterKeybind(Mod, "SoulForm", "O");
        SwitchBody = KeybindLoader.RegisterKeybind(Mod, "SwitchBody", "P");
        SlotKeys = Array.AsReadOnly(new[] {
            KeybindLoader.RegisterKeybind(Mod, "SkillSlot1", "Z"),
            KeybindLoader.RegisterKeybind(Mod, "SkillSlot2", "X"),
            KeybindLoader.RegisterKeybind(Mod, "SkillSlot3", "C"),
            KeybindLoader.RegisterKeybind(Mod, "SkillSlot4", "V")
        });
        for (int i = 1; i <= SlotCount; i++)
        {
            string suffix = "Keybinds.SkillSlot" + i;
            Language.GetOrRegister("Mods." + Mod.Name + "." + suffix + ".DisplayName", () => LibraryText.Get(suffix));
        }
    }

    /// <summary>热重载时释放按键引用，实际注册由 tModLoader 清理。</summary>
    public override void Unload()
    {
        SlotKeys = Array.Empty<ModKeybind>();
        SoulForm = SwitchBody = null;
    }

    /// <summary>查找唯一接收技能输入的角色，供按键、技能栏和选人预览共用；冲突时返回 null。</summary>
    public static CharacterLib GetInputCharacter(Player player)
    {
        if (player == null) return null;
        CharacterLib target = null;
        foreach (var component in player.ModPlayers)
        {
            if (component is not CharacterLib character || !character.IsSelected
                || !character.AcceptsSkillInput || !character.SkillsEnabled) continue;
            if (target != null) return null;
            target = character;
        }
        return target;
    }
}

/// <summary>每位玩家只派发给一个已启用的角色，按住按键不会每帧重复消耗充能。</summary>
[Autoload(false)]
public sealed class SkillInputPlayer : ModPlayer
{
    private const string LoadoutsKey = "CharacterRely.SkillLoadouts";
    private Dictionary<string, string[]> loadouts = new(StringComparer.Ordinal);

    /// <summary>玩家克隆不能共享可变的装配表；技能实例和 Cost 由角色组件分别管理。</summary>
    public override ModPlayer Clone(Player newEntity)
    {
        var clone = (SkillInputPlayer)base.Clone(newEntity);
        clone.loadouts = new(StringComparer.Ordinal);
        foreach (var pair in loadouts) clone.loadouts.Add(pair.Key, (string[])pair.Value.Clone());
        return clone;
    }

    internal string[] GetLoadout(string characterId)
        => characterId != null && loadouts.TryGetValue(characterId, out string[] ids) ? (string[])ids.Clone() : null;

    internal void StoreLoadout(string characterId, string[] ids)
    {
        if (characterId != null) loadouts[characterId] = (string[])ids.Clone();
    }

    /// <summary>按稳定角色 ID 保存四个技能 ID，角色模组暂时卸载时也保留其选择。</summary>
    public override void SaveData(TagCompound tag)
    {
        var entries = new List<TagCompound>();
        foreach (var pair in loadouts)
            entries.Add(new TagCompound { ["Character"] = pair.Key, ["Slots"] = new List<string>(pair.Value) });
        if (entries.Count > 0) tag[LoadoutsKey] = entries;
    }

    public override void LoadData(TagCompound tag)
    {
        loadouts = new(StringComparer.Ordinal);
        if (!tag.ContainsKey(LoadoutsKey)) return;
        foreach (TagCompound entry in tag.GetList<TagCompound>(LoadoutsKey))
        {
            string id = entry.GetString("Character");
            if (string.IsNullOrWhiteSpace(id)) continue;
            IList<string> saved = entry.GetList<string>("Slots");
            string[] ids = new string[SkillKeybindSystem.SlotCount];
            for (int i = 0; i < ids.Length; i++) ids[i] = i < saved.Count ? saved[i] ?? string.Empty : string.Empty;
            loadouts[id] = ids;
        }
    }

    /// <summary>
    /// 此通用命中回调同时覆盖武器与所属弹幕，不分别订阅两种回调，避免重复计数。
    /// 仅命中方客户端累计；不因服务器或其他客户端收到伤害同步而重复获得 Cost。
    /// </summary>
    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        if (Main.netMode == NetmodeID.Server || Player.whoAmI != Main.myPlayer || damageDone <= 0
            || target.friendly || target.immortal) return;
        Player.GetModPlayer<CharacterSelectionPlayer>().SelectedCharacter?.RecordCostHit();
    }

    /// <summary>仅本地玩家在正常游戏操作时处理输入；主菜单、聊天和背包中不释放技能。</summary>
    public override void ProcessTriggers(TriggersSet triggersSet)
    {
        if (Main.dedServ || Main.gameMenu || Main.gamePaused || Main.blockInput || Main.drawingPlayerChat
            || Main.editSign || Main.editChest || Main.playerInventory || Player.mouseInterface
            || Player.whoAmI != Main.myPlayer || !Player.active || Player.dead) return;

        CharacterLib target = SkillKeybindSystem.GetInputCharacter(Player);
        if (target == null) return;
        if (target is TestCharacter demo && demo.Bodies != null)
        {
            if (SkillKeybindSystem.SwitchBody.JustPressed) Main.NewText(demo.BodyDemo("swap"));
            else if (SkillKeybindSystem.SoulForm.JustPressed)
                Main.NewText(demo.BodyDemo(demo.Bodies["Soul"].Mode == BodyMode.Follow ? "replay" : "soul"));
        }
        for (int slot = 0; slot < SkillKeybindSystem.SlotKeys.Count; slot++)
            if (SkillKeybindSystem.SlotKeys[slot].JustPressed) target.TryUseSkill(slot);
    }
}
