using System;
using System.Collections.Generic;
using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Spine;
using Terraria;
using Terraria.DataStructures;

namespace CharacterRely.Content.ModCharacter;

/// <summary>每个槽位预分配并反复写入，动作和攻击事件共用一个时间戳。</summary>
internal sealed class BodyFrame
{
    internal long Tick;
    internal Vector2 Center, Velocity;
    internal int Facing;
    internal VanillaItemActionFrame Item;
    internal BodyPose Pose;
    internal readonly List<Action<CharacterBody>> Attacks = new();
    internal readonly List<DrawData> Held = new();

    internal void Capture(CharacterLib owner, long tick)
    {
        var p = owner.Player;
        Tick = tick;
        Center = p.Center;
        Velocity = p.velocity;
        Facing = p.direction;
        if (Main.dedServ) return;
        Item = VanillaItemActionFrame.Capture(p);
        var animator = owner.Animator;
        if (animator.FlipX != (Facing < 0)) animator.FlipX = Facing < 0;
        (Pose ??= new BodyPose(animator.Skeleton.Data)).Read(animator);
    }

    internal void DrawItem(Vector2 center, Color tint)
    {
        if (Held.Count == 0) return;
        var batch = Main.spriteBatch;
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
            DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
        try
        {
            foreach (var source in Held)
            {
                DrawData item = source;
                item.position += center - Main.screenPosition;
                item.color = new Color(item.color.ToVector4() * tint.ToVector4());
                item.Draw(batch);
            }
        }
        finally { batch.End(); }
    }

    internal void Clear()
    {
        Attacks.Clear();
        Held.Clear();
    }
}

/// <summary>保存已经叠加 IK、持物和技能层的最终骨骼矩阵，而非只记正在播放的动画名。</summary>
internal sealed class BodyPose
{
    private readonly Skeleton snapshot;
    private readonly bool[] visible;
    internal BodyPose(SkeletonData data)
    {
        snapshot = new Skeleton(data);
        visible = new bool[data.Slots.Count];
    }
    internal void Read(SpinePlayer from)
    {
        Copy(from.Skeleton, snapshot);
        from.SlotVisibility.CopyTo(visible);
    }
    internal void Apply(SpinePlayer to)
    {
        Copy(snapshot, to.Skeleton);
        visible.AsSpan().CopyTo(to.SlotVisibility);
    }

    private static void Copy(Skeleton from, Skeleton to)
    {
        to.ScaleX = from.ScaleX; to.ScaleY = from.ScaleY;
        to.R = from.R; to.G = from.G; to.B = from.B; to.A = from.A;
        for (int i = 0; i < from.Bones.Count; i++)
        {
            Bone a = from.Bones.Items[i], b = to.Bones.Items[i];
            b.a = a.a; b.b = a.b; b.c = a.c; b.d = a.d;
            b.worldX = a.worldX; b.worldY = a.worldY;
            b.active = a.active;
        }
        for (int i = 0; i < from.Slots.Count; i++)
        {
            Slot a = from.Slots.Items[i], b = to.Slots.Items[i];
            b.Attachment = a.Attachment;
            b.r = a.r; b.g = a.g; b.b = a.b; b.a = a.a;
            b.r2 = a.r2; b.g2 = a.g2; b.b2 = a.b2; b.hasSecondColor = a.hasSecondColor;
            b.deform.Resize(a.deform.Count);
            Array.Copy(a.deform.Items, b.deform.Items, a.deform.Count);
            to.DrawOrder.Items[i] = to.Slots.Items[from.DrawOrder.Items[i].Data.Index];
        }
    }
}
