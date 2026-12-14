using System;
using CharacterRely.Content.ModCharacter;
using Terraria;

namespace CharacterRely.Content.SkillSystem;

/// <summary>
/// 每位玩家独立持有的技能模块。构造时只填写 Info，不访问玩家、动画或图形资源。
/// 角色通过 CreateSkills 注入全新实例，基类自动推进充能和持续时间。
/// </summary>
public abstract class Skill
{
    /// <summary>回调期间防止重复释放；释放实例后禁止使用旧引用。</summary>
    private bool invoking, released;

    /// <summary>只读展示与配置数据，可以供角色选择 UI 读取和共享。</summary>
    public SkillInfo Info { get; }
    /// <summary>所属角色，注入角色的技能数组后赋值。</summary>
    public CharacterLib Owner { get; private set; }
    /// <summary>所属玩家；仅运行时回调中访问，不要在构造时访问。</summary>
    protected Player Player => Owner?.Player;
    /// <summary>角色内唯一的技能 ID，不使用显示名称作为索引。</summary>
    public string Id => Info.Id;
    /// <summary>技能显示名称。</summary>
    public virtual string Name => Info.Name;
    /// <summary>技能介绍，供角色确认 UI 使用。</summary>
    public string Description => Info.Description;
    /// <summary>完整模组图标路径；未提供时由 UI 自行选择占位图。</summary>
    public string IconPath => Info.IconPath;
    /// <summary>是否正在执行持续技能。</summary>
    public bool IsActive { get; private set; }
    /// <summary>当前可用充能次数，成功释放消耗一次。</summary>
    public int Count { get; private set; }
    /// <summary>最大充能次数。</summary>
    public int MaxCount => Info.MaxCount;
    /// <summary>成功释放消耗的角色共享点数，默认使用 Info；可重写实现状态减耗。UI 也会读取，查询时不要修改状态。</summary>
    public virtual int Cost => Info.Cost;
    /// <summary>当前实际 Cost 消耗；角色关闭 Cost 时为零，负消耗按零处理。预扣和 UI 使用同一规则。</summary>
    public int RequiredCost => Owner?.UsesCost == false ? 0 : Math.Max(0, Cost);
    /// <summary>当前角色是否付得起本技能的 Cost，仅检查资源；不检查冷却、状态或自定义条件。</summary>
    public bool HasEnoughCost => Owner != null && Owner.CurrentCost >= RequiredCost;
    /// <summary>下一次充能恢复的剩余游戏帧数，0 表示不在充能。</summary>
    public int CooldownRemaining { get; private set; }
    /// <summary>默认起手即冷却；连段技能可返回 false，在用完次数时调用 StartCooldown，结束时也会兜底启动。</summary>
    protected virtual bool CooldownStartsOnUse => true;
    /// <summary>本次持续技能已经执行的帧数；即时技能为 0。</summary>
    public int ElapsedTicks { get; private set; }
    /// <summary>持续技能的执行进度，范围 0～1；即时技能为 0。</summary>
    public float Progress => Info.DurationTicks == 0 ? 0f
        : Math.Min(1f, ElapsedTicks / (float)Info.DurationTicks);

    /// <summary>创建满充能的新技能；信息对象可以共享，技能实例不可以共享。</summary>
    protected Skill(SkillInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        Info = info;
        Count = info.MaxCount;
    }

    /// <summary>
    /// 尝试释放。必须装配，且角色启用、存活、有充能和足够 Cost，并满足自定义条件。
    /// OnUse 返回 true 后才消耗充能；失败或抛异常会退还预扣的 Cost。效果网络同步由技能自己负责。
    /// </summary>
    public bool TryUse()
    {
        if (released || invoking || Owner == null || !Owner.CanUseSkills || IsActive || Count <= 0
            || !Owner.IsSkillEquipped(this) || !HasEnoughCost)
            return false;
        invoking = true;
        bool reserved = false, succeeded = false;
        int reservedCost = 0;
        try
        {
            if (!CanUse() || released || !(reserved = Owner.BeginSkillUse(this, out reservedCost))) return false;
            if (!OnUse() || released) return false;
            Count--;
            ElapsedTicks = 0;
            IsActive = Info.DurationTicks > 0;
            if (Info.CooldownTicks == 0)
                Count = MaxCount;
            else if (CooldownStartsOnUse)
                StartCooldown();
            return succeeded = true;
        }
        finally
        {
            try { if (reserved) Owner.EndSkillUse(reservedCost, succeeded); }
            finally { invoking = false; }
        }
    }

    /// <summary>额外释放条件，例如魔力或角色状态；只检查，不消耗资源。</summary>
    protected virtual bool CanUse() => true;
    /// <summary>
    /// 执行一次技能效果，可调用角色动作入口或生成弹幕。成功返回 true，失败返回 false。
    /// 成功返回后才进入持续状态；持续期间逻辑写在 UpdateActive 中，即时技能仅执行此回调。
    /// </summary>
    protected abstract bool OnUse();
    /// <summary>持续技能每帧调用一次；可读取 ElapsedTicks，或调用 End 提前结束。</summary>
    protected virtual void UpdateActive() { }
    /// <summary>持续技能结束时调用一次；中断时 interrupted 为 true，即时技能不调用。</summary>
    protected virtual void OnEnd(bool interrupted) { }

    /// <summary>按技能配置启动充能冷却；已在冷却时不会重置倒计时，技能栏使用同一计时。</summary>
    protected void StartCooldown()
    {
        if (CooldownRemaining > 0 || Count >= MaxCount) return;
        if (Info.CooldownTicks == 0) Count = MaxCount;
        else CooldownRemaining = Info.CooldownTicks;
    }

    /// <summary>结束当前持续技能，不返还充能、不清除冷却。死亡、停用、释放实例时按中断处理。</summary>
    public void End(bool interrupted = false)
    {
        if (!IsActive) return;
        IsActive = false;
        bool previousInvoking = invoking;
        invoking = true;
        try { OnEnd(interrupted); }
        finally
        {
            if (!CooldownStartsOnUse) StartCooldown();
            invoking = previousInvoking;
        }
    }

    /// <summary>绑定一次，防止静态技能数组导致多个玩家共享充能与状态。</summary>
    internal void Bind(CharacterLib owner)
    {
        if (Owner != null || released)
            throw new InvalidOperationException($"技能 '{Id}' 已被绑定或释放。CreateSkills 必须返回全新实例。");
        Owner = owner;
    }

    /// <summary>基类每游戏帧推进一次；充能依次恢复，并与技能持续时间同时计时。</summary>
    internal void Update()
    {
        if (released) return;
        if (CooldownRemaining > 0 && --CooldownRemaining == 0)
        {
            Count++;
            if (Count < MaxCount) CooldownRemaining = Info.CooldownTicks;
        }
        if (!IsActive) return;
        ElapsedTicks++;
        UpdateActive();
        if (IsActive && ElapsedTicks >= Info.DurationTicks) End();
    }

    /// <summary>角色释放时中断持续技能，旧引用随后不能再使用。</summary>
    internal void Release()
    {
        released = true;
        End(interrupted: true);
    }
}
