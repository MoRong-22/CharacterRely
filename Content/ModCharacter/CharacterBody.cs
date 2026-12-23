using System;
using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace CharacterRely.Content.ModCharacter;

public enum BodyMode { Controlled, Follow, Replay, Standby, Autonomous, Hidden }

/// <summary>副机的外观。缺省使用主模型；独立模型由角色模组加载和管理。</summary>
public sealed record BodyForm(string Id, float Scale, Color Tint, Vector2 DrawOffset,
    SpineAsset Asset = null, string Idle = null);

/// <summary>机体的世界状态。只有控制机体占用 Terraria.Player，其他机体不占玩家、NPC 或弹幕槽。</summary>
public sealed class CharacterBody
{
    private readonly BodyManager manager;
    private SpinePlayer actor;
    private BodyForm form;
    private long joined;
    internal int FirstAttack { get; private set; }
    internal CharacterBody(BodyManager manager, string id, BodyForm form, BodyMode mode)
    {
        this.manager = manager;
        Id = id;
        Mode = mode;
        this.form = form;
        joined = manager.Tick;
        FirstAttack = manager.AttackCount;
    }

    public string Id { get; }
    public BodyMode Mode { get; private set; }
    public string Form => form.Id;
    public Vector2 Center { get; internal set; }
    public Vector2 Velocity { get; internal set; }
    public int Direction { get; internal set; } = 1;
    public Vector2 Offset { get; set; }
    public Vector2 Bottom => Center + new Vector2(0, manager.Owner.Player.height * 0.5f);
    public Rectangle Hitbox => Utils.CenteredRectangle(Center, manager.Owner.Player.Size);
    public bool IsControlled => Mode == BodyMode.Controlled;
    public bool IsReplaying => Mode == BodyMode.Replay && Echo != null;
    public VanillaItemActionFrame ItemFrame => Echo?.Item ?? default;
    public Action<CharacterBody> Think { get; set; }
    internal BodyFrame Echo { get; private set; }
    internal bool CustomModel => form.Asset != null;
    internal bool DrawSeparately => CustomModel || form.Tint != Color.White || form.Scale != manager.Owner.CharacterScale || form.DrawOffset != Vector2.Zero;
    public SpinePlayer Animator => IsControlled && !CustomModel ? manager.Owner.Animator : actor ??= CreateActor();
    internal int Revision { get; private set; }

    private SpinePlayer CreateActor()
    {
        var model = (form.Asset ?? manager.Model).CreatePlayer();
        if (form.Idle != null) model.Play(form.Idle);
        return model;
    }

    public void SetMode(BodyMode mode)
    {
        if (mode == Mode) return;
        if (mode == BodyMode.Controlled || IsControlled)
            throw new InvalidOperationException("请用 SwitchControl 交接控制权。");
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        Enter(mode);
    }

    internal void Enter(BodyMode mode)
    {
        Mode = mode;
        joined = manager.Tick;
        FirstAttack = manager.AttackCount;
        Echo = null;
        Revision++;
        if (mode == BodyMode.Standby) Velocity = Vector2.Zero;
        if (mode is BodyMode.Controlled or BodyMode.Hidden or BodyMode.Standby or BodyMode.Autonomous) Release();
    }

    public void ChangeForm(string id)
    {
        if (Form == id) return;
        var next = manager.GetForm(id);
        Release();
        form = next;
        Enter(Mode);
    }

    public void MoveTo(Vector2 center, Vector2 velocity, int direction)
    {
        if (IsControlled) throw new InvalidOperationException("控制机体由 Player 移动。");
        Center = center;
        Velocity = velocity;
        Direction = direction < 0 ? -1 : 1;
    }

    internal void Copy(Player player)
    {
        Center = player.Center;
        Velocity = player.velocity;
        Direction = player.direction;
    }

    internal void Step(BodyFrame past)
    {
        if (Mode == BodyMode.Hidden) return;
        if (Mode == BodyMode.Autonomous) Think?.Invoke(this);
        if ((Mode is BodyMode.Follow or BodyMode.Replay) && past != null)
        {
            MoveTo(past.Center + new Vector2(Offset.X * past.Facing, Offset.Y), past.Velocity, past.Facing);
            Echo = past;
        }
        if (!Main.dedServ && (!IsControlled || CustomModel))
        {
            var model = Animator;
            if (!CustomModel && Echo != null) Echo.Pose?.Apply(model);
            else
            {
                model.FlipX = Direction < 0;
                model.Update(1f / 60f);
            }
        }
        if (IsReplaying && past != null && past.Tick >= joined)
            manager.Dispatch(this, past, past.Tick == joined ? FirstAttack : 0);
    }

    internal void Draw(GraphicsDevice device)
    {
        if (Mode == BodyMode.Hidden) return;
        Animator.Draw(device, Bottom + form.DrawOffset - Main.screenPosition, form.Scale,
            form.Tint, viewMatrix: Main.GameViewMatrix.TransformationMatrix);
        if (IsReplaying && !CustomModel) Echo.DrawItem(Center, form.Tint);
    }

    internal void Release()
    {
        actor?.Dispose();
        actor = null;
        Echo = null;
    }
}
