using System;
using System.Collections.Generic;
using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Spine;
using Terraria;

namespace CharacterRely.Content.ModCharacter;

public abstract partial class CharacterLib
{
    private HeadLookBinding headLook;

    /// <summary>
    /// 在 UpdateAnimation 中逐帧调用：条件满足时让头部朝鼠标转动，否则立即恢复当前动画。
    /// 在动画、IK 和左右镜像计算后应用，头部子骨骼一起跟随，不修改原动画数据。
    /// 使用基类的绘制坐标 Player.Bottom 和 CharacterScale；模型初始姿势应面朝右。
    /// 只读取本地玩家的鼠标，不会让其他玩家的角色跟随你的鼠标，也不自动同步联网朝向。
    /// </summary>
    /// <param name="enabled">本帧是否满足转头条件；关闭时也应传 false 调用。</param>
    /// <param name="headBoneName">Spine 头部骨骼名，不是贴图或插槽名；默认 head。</param>
    /// <param name="maxRotation">相对本帧动画朝向的最大转角，单位弧度，范围 0～π；默认 45°。</param>
    /// <returns>条件满足且头部骨骼绑定成功时为 true；关闭、非本地玩家或骨骼不存在时为 false。</returns>
    public bool UpdateHeadLookAtMouse(bool enabled, string headBoneName = "head", float maxRotation = MathHelper.PiOver4)
    {
        if (!enabled || !CanTrackMouse())
        {
            headLook?.SetEnabled(false);
            return false;
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(headBoneName);
        if (!float.IsFinite(maxRotation) || maxRotation < 0f || maxRotation > MathHelper.Pi)
            throw new ArgumentOutOfRangeException(nameof(maxRotation), "最大转头角度应在 0～π 弧度之间。");
        SpinePlayer playerAnimator = Animator;
        if (headLook == null || headLook.BoneName != headBoneName)
        {
            headLook?.Dispose();
            headLook = null;
            Bone head = playerAnimator.Skeleton.FindBone(headBoneName);
            if (head == null) return false;
            headLook = new HeadLookBinding(this, playerAnimator, head);
        }
        headLook.MaxRotation = maxRotation;
        headLook.SetEnabled(true);
        // 方向取本帧玩家值，避免本次动画更新仍使用上一帧镜像；设置会重新计算姿势。
        playerAnimator.FlipX = Player.direction < 0;
        return true;
    }

    private bool CanTrackMouse() => !Main.dedServ && !Main.gameMenu && IsSelected
        && Player != null && Player.active && !Player.dead && Player.whoAmI == Main.myPlayer;

    /// <summary>独立姿势层，只旋转本帧世界矩阵，禁用后由播放器重新得到原动画。</summary>
    private sealed class HeadLookBinding : IDisposable
    {
        private readonly CharacterLib owner;
        private readonly SpinePlayer animator;
        private readonly Bone head;
        private readonly Bone[] descendants;
        private readonly Vector2 localForward;
        private bool enabled, disposed;
        internal string BoneName => head.Data.Name;
        internal float MaxRotation;

        internal HeadLookBinding(CharacterLib owner, SpinePlayer animator, Bone head)
        {
            this.owner = owner;
            this.animator = animator;
            this.head = head;
            // 头骨 X 轴可能指向头顶，不能直接将 X 轴对准鼠标。
            // 从初始姿势反算“面朝右”的局部向量，保留作者设置的骨骼轴角度。
            var setup = new Skeleton(animator.Skeleton.Data);
            setup.UpdateWorldTransform();
            Bone setupHead = setup.FindBone(head.Data.Name);
            float determinant = setupHead.A * setupHead.D - setupHead.B * setupHead.C;
            if (MathF.Abs(determinant) < 0.000001f)
                throw new InvalidOperationException("头部初始缩放为零，无法计算面朝方向。");
            localForward = new Vector2(setupHead.D, -setupHead.C) / determinant;
            var children = new List<Bone>();
            foreach (Bone bone in animator.Skeleton.Bones)
                for (Bone parent = bone.Parent; parent != null; parent = parent.Parent)
                    if (ReferenceEquals(parent, head)) { children.Add(bone); break; }
            descendants = children.ToArray();
            animator.WorldPoseApplied += Apply;
        }

        internal void SetEnabled(bool value)
        {
            if (enabled == value) return;
            enabled = value;
            // 开启时由调用方设置镜像并刷新；关闭要立即恢复，不能残留最后一次转头姿势。
            if (!enabled && !animator.IsDisposed) animator.RefreshWorldPose();
        }

        private void Apply()
        {
            if (disposed || !enabled || !head.Active || !owner.CanTrackMouse()) return;
            float scale = owner.CharacterScale;
            if (!float.IsFinite(scale) || scale <= 0f) return;
            Vector2 headWorld = owner.Player.Bottom + new Vector2(head.WorldX, -head.WorldY) * scale;
            Vector2 target = Main.MouseWorld - headWorld;
            // Terraria 的 Y 向下，Spine 的 Y 向上；两者都已经包含左右朝向。
            target.Y = -target.Y;
            Vector2 forward = new(head.A * localForward.X + head.B * localForward.Y,
                head.C * localForward.X + head.D * localForward.Y);
            if (!float.IsFinite(target.X) || !float.IsFinite(target.Y)
                || target.LengthSquared() < 0.000001f || forward.LengthSquared() < 0.000001f) return;
            float angle = MathHelper.WrapAngle(MathF.Atan2(target.Y, target.X) - MathF.Atan2(forward.Y, forward.X));
            angle = MathHelper.Clamp(angle, -MaxRotation, MaxRotation);
            float degrees = MathHelper.ToDegrees(angle), sin = MathF.Sin(angle), cos = MathF.Cos(angle);
            head.RotateWorld(degrees);
            foreach (Bone child in descendants)
            {
                if (!child.Active) continue;
                float x = child.WorldX - head.WorldX, y = child.WorldY - head.WorldY;
                child.worldX = head.WorldX + cos * x - sin * y;
                child.worldY = head.WorldY + sin * x + cos * y;
                child.RotateWorld(degrees);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            animator.WorldPoseApplied -= Apply;
            if (!animator.IsDisposed) animator.RefreshWorldPose();
        }
    }
}
