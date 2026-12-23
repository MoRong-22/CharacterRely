using System;
using System.Collections.Generic;
using System.IO;
using CharacterRely.Content.SkillSystem;
using Terraria;
using Terraria.ID;

namespace CharacterRely.Content.ModCharacter;

/// <summary>角色的四个装配槽与共享 Cost；技能本身仍各自保存充能和冷却。</summary>
public abstract partial class CharacterLib
{
    private Skill[] equippedSkills;
    private IReadOnlyList<Skill> equippedSkillsView;
    private bool changingEquipment, invokingSkill;
    private int currentCost, costHitProgress, costRegenTicks;
    private bool costInitialized;

    /// <summary>是否使用共享 Cost；false 时技能不检查、不消耗 Cost，界面也隐藏 Cost。冷却与充能仍生效。</summary>
    public virtual bool UsesCost => true;
    /// <summary>本角色的 Cost 上限，默认五点；可重写，负数按零处理。配置也会被角色预览读取。</summary>
    public virtual int MaxCost => SkillInfo.MaximumCost;
    /// <summary>每个玩家实例首次使用资源时的初始 Cost，自动限制在 0～MaxCost；默认零，不会每帧补满。</summary>
    public virtual int InitialCost => 0;
    /// <summary>当前共享点数；关闭 Cost 时返回零。切换技能装配不会重置。</summary>
    public int CurrentCost
    {
        get { EnsureCostInitialized(); return UsesCost ? currentCost : 0; }
    }
    /// <summary>旧接口保留的默认命中次数；角色请重写 CostHitsRequired 配置实际规则。</summary>
    public const int HitsPerCost = 10;
    /// <summary>每次自动命中奖励所需的有效命中次数；默认十次，零或负数关闭此恢复途径。</summary>
    public virtual int CostHitsRequired => HitsPerCost;
    /// <summary>达到命中次数后获得的 Cost，默认一点；零或负数关闭命中奖励。</summary>
    public virtual int CostPerHitReward => 1;
    /// <summary>自动恢复的间隔，单位游戏 tick（60 tick 约一秒）；默认零，表示关闭自动恢复。</summary>
    public virtual int CostRegenIntervalTicks => 0;
    /// <summary>每次自动恢复的 Cost，默认一点；零或负数关闭自动恢复。</summary>
    public virtual int CostRegenAmount => 1;
    /// <summary>距离下次命中奖励已累计的次数；关闭命中恢复或满点时显示零。</summary>
    public int CostHitProgress
    {
        get
        {
            EnsureCostInitialized();
            return UsesCost && CostHitsRequired > 0 && CostPerHitReward > 0 ? costHitProgress : 0;
        }
    }

    /// <summary>固定四个装配槽，空槽为 null；Skills 则是角色注册的完整技能列表。</summary>
    public IReadOnlyList<Skill> EquippedSkills
    {
        get { EnsureSkillEquipment(); return equippedSkillsView; }
    }

    private void EnsureSkillEquipment()
    {
        if (equippedSkills != null) return;
        IReadOnlyList<Skill> available = Skills;
        equippedSkills = new Skill[SkillKeybindSystem.SlotCount];
        equippedSkillsView = Array.AsReadOnly(equippedSkills);
        string[] saved = Player?.GetModPlayer<SkillInputPlayer>().GetLoadout(RegisteredCharacterId);
        if (saved == null)
        {
            for (int i = 0; i < Math.Min(available.Count, equippedSkills.Length); i++)
                equippedSkills[i] = available[i];
        }
        else
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Math.Min(saved.Length, equippedSkills.Length); i++)
                if (!string.IsNullOrWhiteSpace(saved[i]) && used.Add(saved[i]))
                    equippedSkills[i] = GetSkill(saved[i]);
        }
    }

    /// <summary>读取装配槽（0～3）；无效下标或空槽返回 null。</summary>
    public Skill GetEquippedSkill(int slot)
        => (uint)slot < SkillKeybindSystem.SlotCount ? EquippedSkills[slot] : null;

    /// <summary>指定技能实例是否已装配；直接调用 Skill.TryUse 也不能绕过装配限制。</summary>
    public bool IsSkillEquipped(Skill skill)
    {
        if (skill == null || skill.Owner != this) return false;
        foreach (Skill equipped in EquippedSkills)
            if (ReferenceEquals(equipped, skill)) return true;
        return false;
    }

    /// <summary>
    /// 把已注册技能装到槽位（0～3）；传 null 清空。已有相同技能时交换两槽，禁止重复装配。
    /// 涉及正在释放的技能时拒绝更换；更换不会创建新实例或重置冷却。装配自动随玩家存档。
    /// </summary>
    public bool TryEquipSkill(int slot, string skillId)
    {
        if ((uint)slot >= SkillKeybindSystem.SlotCount || releasingSkills || changingEquipment || invokingSkill)
            return false;
        Skill requested = string.IsNullOrEmpty(skillId) ? null : GetSkill(skillId);
        if (!string.IsNullOrEmpty(skillId) && requested == null) return false;
        EnsureSkillEquipment();
        Skill previous = equippedSkills[slot];
        if (ReferenceEquals(previous, requested)) return true;
        if (previous?.IsActive == true || requested?.IsActive == true) return false;
        changingEquipment = true;
        try
        {
            int otherSlot = requested == null ? -1 : Array.IndexOf(equippedSkills, requested);
            if (otherSlot >= 0) equippedSkills[otherSlot] = previous;
            equippedSkills[slot] = requested;
            string[] ids = new string[equippedSkills.Length];
            for (int i = 0; i < ids.Length; i++) ids[i] = equippedSkills[i]?.Id ?? string.Empty;
            Player?.GetModPlayer<SkillInputPlayer>().StoreLoadout(RegisteredCharacterId, ids);
            if (Player != null && !Main.gameMenu && IsSelected) SendSkillLoadout();
            return true;
        }
        finally { changingEquipment = false; }
    }

    // 仅在选人、入场或换装时把当前四槽发给服务端。仅同步装配，不启动技能或重建冷却。
    internal const byte LoadoutMessage = 2;
    internal void SendSkillLoadout()
    {
        if (Main.netMode != NetmodeID.MultiplayerClient || Player.whoAmI != Main.myPlayer) return;
        var packet = CharacterRelyLibrary.Host.GetPacket();
        packet.Write(CharacterRelyLibrary.PacketId);
        packet.Write(LoadoutMessage);
        packet.Write(RegisteredCharacterId);
        foreach (Skill skill in EquippedSkills) packet.Write(skill?.Id ?? string.Empty);
        packet.Send();
    }

    internal void ReceiveSkillLoadout(BinaryReader reader)
    {
        if (reader.ReadString() != RegisteredCharacterId) return;
        var incoming = new Skill[SkillKeybindSystem.SlotCount];
        for (int i = 0; i < incoming.Length; i++)
        {
            string id = reader.ReadString();
            if (id.Length == 0) continue;
            Skill skill = GetSkill(id);
            if (skill == null || Array.IndexOf(incoming, skill, 0, i) >= 0) return;
            incoming[i] = skill;
        }
        EnsureSkillEquipment();
        for (int i = 0; i < incoming.Length; i++)
            if (equippedSkills[i]?.IsActive == true && equippedSkills[i] != incoming[i]) return;
        incoming.CopyTo(equippedSkills, 0);
    }

    private void EnsureCostInitialized()
    {
        int maximum = Math.Max(0, MaxCost);
        if (!costInitialized)
        {
            currentCost = Math.Clamp(InitialCost, 0, maximum);
            costInitialized = true;
        }
        currentCost = Math.Clamp(currentCost, 0, maximum);
        if (!UsesCost || currentCost == maximum)
        {
            costHitProgress = 0;
            costRegenTicks = 0;
        }
    }

    /// <summary>克隆玩家时仅清理该克隆的资源状态，首次访问按该角色配置初始化。</summary>
    private void ResetCostState()
    {
        currentCost = costHitProgress = costRegenTicks = 0;
        costInitialized = false;
    }

    /// <summary>增加共享 Cost 并限制到角色上限，返回实际增加量；可在击杀、受伤、被动等自定义逻辑中调用。关闭 Cost 时不增加。</summary>
    public int RestoreCost(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        return UsesCost ? RestoreCostCore(amount) : 0;
    }

    private int RestoreCostCore(int amount)
    {
        EnsureCostInitialized();
        int maximum = Math.Max(0, MaxCost);
        // 先计算剩余容量再相加，避免大数值奖励溢出。
        int restored = Math.Min(amount, maximum - currentCost);
        currentCost += restored;
        if (currentCost == maximum) costHitProgress = costRegenTicks = 0;
        return restored;
    }

    /// <summary>设置当前 Cost，非负数自动限制到上限；关闭 Cost 时不修改。重置命中和自动恢复进度，不改变冷却或充能。</summary>
    public void SetCost(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (!UsesCost) return;
        EnsureCostInitialized();
        currentCost = Math.Min(amount, Math.Max(0, MaxCost));
        costHitProgress = costRegenTicks = 0;
    }

    /// <summary>尝试扣除指定点数，资源不足时不扣除；供持续消耗等自定义逻辑使用。技能释放由库自动扣款，无需重复调用。</summary>
    public bool TrySpendCost(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (amount == 0) return true;
        if (!UsesCost || CurrentCost < amount) return false;
        currentCost -= amount;
        return true;
    }

    /// <summary>有效伤害命中由通用玩家组件计数，按角色配置奖励；关闭恢复或满点时不预存命中。</summary>
    internal void RecordCostHit()
    {
        if (!UsesCost || !CanUseSkills) return;
        EnsureCostInitialized();
        int hits = CostHitsRequired, reward = CostPerHitReward;
        if (hits <= 0 || reward <= 0 || currentCost >= Math.Max(0, MaxCost))
        {
            costHitProgress = 0;
            return;
        }
        if (++costHitProgress < hits) return;
        costHitProgress = 0;
        RestoreCost(reward);
    }

    /// <summary>仅活动角色所属客户端推进自动恢复；菜单、暂停、死亡和禁用技能时不推进，满点不预存恢复时间。</summary>
    private void UpdateCostRegeneration()
    {
        if (!CanUseSkills || Main.gameMenu || Main.gamePaused || Main.netMode == NetmodeID.Server
            || Player.whoAmI != Main.myPlayer) return;
        EnsureCostInitialized();
        int interval = CostRegenIntervalTicks, amount = CostRegenAmount;
        if (!UsesCost || interval <= 0 || amount <= 0 || currentCost >= Math.Max(0, MaxCost))
        {
            costRegenTicks = 0;
            return;
        }
        if (++costRegenTicks < interval) return;
        costRegenTicks = 0;
        RestoreCost(amount);
    }

    /// <summary>回调执行前预扣 Cost 并阻止同角色的嵌套释放，失败时由 EndSkillUse 退还。</summary>
    internal bool BeginSkillUse(Skill skill, out int reservedCost)
    {
        reservedCost = 0;
        if (invokingSkill || changingEquipment || !CanUseSkills || !IsSkillEquipped(skill)) return false;
        int cost = skill.RequiredCost;
        if (!TrySpendCost(cost)) return false;
        reservedCost = cost;
        invokingSkill = true;
        return true;
    }

    internal void EndSkillUse(int cost, bool succeeded)
    {
        // 使用本次实际预扣数额；OnUse 可能改变技能消耗或切换 UsesCost，不能重新计算退款。
        try { if (!succeeded && cost > 0) RestoreCostCore(cost); }
        finally { invokingSkill = false; }
    }
}
