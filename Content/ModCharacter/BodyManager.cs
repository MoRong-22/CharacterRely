using System;
using System.Collections.Generic;
using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;

namespace CharacterRely.Content.ModCharacter;

/// <summary>一个角色实例的机体规则。使用 with 创建变更后的副本，同一组共享一条轨迹。</summary>
public sealed record BodyOptions(
    int FollowDelayFrames = BodyOptions.DefaultDelay,
    bool EnableBodySwitch = true,
    bool EnableReplayAttacks = true,
    bool AllowReturnWhenDisabled = false)
{
    public const int DefaultDelay = 8, MinDelay = 1, MaxDelay = 120;
}

/// <summary>一个角色一条历史。按游戏帧而非渲染次数推进；每条攻击由本地拥有者重演。</summary>
public sealed partial class BodyManager
{
    private readonly Dictionary<string, CharacterBody> bodies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BodyForm> forms = new(StringComparer.Ordinal);
    private BodyFrame[] history = Array.Empty<BodyFrame>();
    private readonly string primaryId;
    private BodyOptions pendingOptions;
    public BodyOptions Options { get; private set; }
    public bool ReplayAttacksEnabled => Options.EnableReplayAttacks;
    public bool BodySwitchEnabled => Options.EnableBodySwitch;
    private bool dispatching, disposed, updating;
    private int valid;
    private Vector2 previous;
    internal long Tick { get; private set; }
    internal SpineAsset Model { get; }
    public CharacterLib Owner { get; }
    public CharacterBody ActiveBody { get; private set; }
    public CharacterBody this[string id] => bodies[id];
    public int Delay => history.Length - 2;
    internal bool Recording
    {
        get
        {
            if (!ReplayAttacksEnabled || disposed || dispatching || Main.netMode != NetmodeID.SinglePlayer || Owner.Player.whoAmI != Main.myPlayer) return false;
            foreach (var body in bodies.Values) if (body.Mode == BodyMode.Replay) return true;
            return false;
        }
    }
    public bool ReplayingAttack => dispatching;
    public IEnumerable<CharacterBody> All => bodies.Values;
    private BodyFrame Current => history[Tick % history.Length];
    internal int AttackCount => Current.Attacks.Count;
    internal BodyFrame Latest => valid == 0 ? null : history[(Tick - 1) % history.Length];

    internal BodyManager(CharacterLib owner, SpineAsset model, string primary, BodyOptions options)
    {
        Owner = owner;
        Model = model;
        primaryId = primary;
        Configure(options);
        DefineForm(new(primary, owner.CharacterScale, Color.White, Vector2.Zero, Idle:
            System.Linq.Enumerable.Contains(model.AnimationNames, owner.PreviewAnimationName) ? owner.PreviewAnimationName : null));
        ActiveBody = new(this, primary, forms[primary], BodyMode.Controlled);
        bodies.Add(primary, ActiveBody);
        ActiveBody.Copy(owner.Player);
    }

    /// <summary>仅修改此实例。回放或自主更新中调用时，在本帧遍历完成后应用最后一组规则。</summary>
    public void Configure(BodyOptions options)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(options);
        int delay = options.FollowDelayFrames;
        if (delay is < BodyOptions.MinDelay or > BodyOptions.MaxDelay)
            throw new ArgumentOutOfRangeException(nameof(options), "跟随延迟须在 1～120 帧之间。");
        if (updating) { pendingOptions = options; return; }
        if (options == Options) return;
        bool stopAttacks = Options?.EnableReplayAttacks == true && !options.EnableReplayAttacks;
        Options = options;
        if (delay != Delay)
        {
            // 当前捕获、下一次写入和正在绘制的回放不能共用一帧。保留已有骨架缓存。
            int oldLength = history.Length;
            Array.Resize(ref history, delay + 2);
            for (int i = oldLength; i < history.Length; i++) history[i] = new();
            ResetHistory();
        }
        else if (stopAttacks)
        {
            // 保留位移和姿势；清掉已排队的攻击，并使附着在分身上的持续技能失效。
            foreach (var frame in history) frame.Attacks.Clear();
            foreach (var body in bodies.Values)
                if (body.Mode == BodyMode.Replay) body.Enter(BodyMode.Replay);
        }
    }

    public void DefineForm(BodyForm form)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(form.Id);
        if (!float.IsFinite(form.Scale) || form.Scale <= 0) throw new ArgumentOutOfRangeException(nameof(form));
        forms.Add(form.Id, form);
    }
    internal BodyForm GetForm(string id) => forms[id];

    public CharacterBody Add(string id, string form, BodyMode mode = BodyMode.Follow)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (updating || !Enum.IsDefined(mode) || mode == BodyMode.Controlled) throw new InvalidOperationException();
        var body = new CharacterBody(this, id, forms[form], mode);
        body.Copy(Owner.Player);
        bodies.Add(id, body);
        return body;
    }

    /// <summary>仅把玩家控制权交给已有机体。旧机体停留，不交换背包，不清除冷却。</summary>
    public bool SwitchControl(string id)
    {
        if (disposed || updating || Main.netMode != NetmodeID.SinglePlayer || !bodies.TryGetValue(id, out var target)
            || target.Mode == BodyMode.Hidden) return false;
        if (target == ActiveBody) return true;
        if (!BodySwitchEnabled && !(Options.AllowReturnWhenDisabled && id == primaryId)) return false;
        Player p = Owner.Player;
        if (!p.active || p.dead || p.CCed || p.pulley || p.mount.Active || p.grapCount != 0
            || p.itemAnimation > 0 || p.heldProj >= 0 || p.whoAmI != Main.myPlayer) return false;
        foreach (var skill in Owner.Skills) if (skill.IsActive) return false;
        var from = ActiveBody;
        if (!CanOccupy(p, target.Center) || !Owner.CanSwitchBody(from, target)) return false;
        Transfer(p, target);
        Owner.OnBodySwitched(from, target);
        return true;
    }

    private static bool CanOccupy(Player p, Vector2 center)
    {
        Vector2 corner = center - p.Size * 0.5f, end = corner + p.Size;
        return float.IsFinite(center.X) && float.IsFinite(center.Y)
            && WorldGen.InWorld((int)(corner.X / 16), (int)(corner.Y / 16), 10)
            && WorldGen.InWorld((int)(end.X / 16), (int)(end.Y / 16), 10)
            && !Collision.SolidCollision(corner, p.width, p.height);
    }

    internal void Transfer(Player p, CharacterBody target)
    {
        ActiveBody.Copy(p);
        ActiveBody.Enter(BodyMode.Standby);
        ActiveBody = target;
        target.Enter(BodyMode.Controlled);
        p.Center = target.Center;
        p.velocity = target.Velocity;
        p.ChangeDir(target.Direction);
        p.fallStart = (int)(p.position.Y / 16);
        ResetHistory();
    }

    public void ResetHistory()
    {
        lastSwing = -2;
        struck = null;
        valid = 0;
        foreach (var frame in history) frame.Clear();
        foreach (var body in bodies.Values)
            if (body.Mode is BodyMode.Replay or BodyMode.Follow)
            {
                body.Copy(Owner.Player);
                body.Enter(body.Mode);
            }
    }

    internal void Update()
    {
        Player p = Owner.Player;
        if (valid > 0 && Vector2.DistanceSquared(p.Center, previous) > 192 * 192) ResetHistory();
        ActiveBody.Copy(p);
        previous = p.Center;
        Current.Capture(Owner, Tick);
        Advance();
    }

    internal void Advance()
    {
        BodyFrame past = valid >= Delay ? history[(Tick - Delay) % history.Length] : null;
        updating = true;
        try
        {
            foreach (var body in bodies.Values) body.Step(past);
        }
        finally
        {
            updating = false;
            Tick++;
            valid = Math.Min(valid + 1, history.Length);
            Current.Clear();
            if (pendingOptions != null)
            {
                var pending = pendingOptions;
                pendingOptions = null;
                Configure(pending);
            }
        }
    }

    /// <summary>发生一次实际攻击时登记，回调只执行攻击效果，不再次执行物品或技能的使用入口。</summary>
    public void RecordAttack(Action<CharacterBody> replay)
    {
        ArgumentNullException.ThrowIfNull(replay);
        if (Recording) Current.Attacks.Add(replay);
    }

    internal void Dispatch(CharacterBody body, BodyFrame frame, int first)
    {
        if (!ReplayAttacksEnabled) return;
        dispatching = true;
        int revision = body.Revision;
        try
        {
            for (int i = first; i < frame.Attacks.Count && revision == body.Revision && !disposed; i++)
                frame.Attacks[i](body);
        }
        finally { dispatching = false; }
    }

    internal void Draw(GraphicsDevice device)
    {
        foreach (var body in bodies.Values) if (!body.IsControlled) body.Draw(device);
    }

    internal void Release()
    {
        disposed = true;
        foreach (var frame in history) frame.Clear();
        foreach (var body in bodies.Values) body.Release();
    }
}
