using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CharacterRely.Animation
{
    /// <summary>自定义绘制相对骨骼的层级。</summary>
    public enum BoneDrawOrder
    {
        /// <summary>在受此骨骼及其子骨骼影响的首个可见部件前绘制，自定义内容会被部件遮挡。</summary>
        BehindBone,
        /// <summary>在受此骨骼及其子骨骼影响的最后一个可见部件后绘制，自定义内容会覆盖部件。</summary>
        OverBone
    }

    /// <summary>骨骼附加绘制回调收到的本帧绘制信息。</summary>
    public readonly struct SpineBoneDrawContext
    {
        /// <summary>当前角色绘制所使用的图形设备。</summary>
        public GraphicsDevice GraphicsDevice { get; }
        /// <summary>可在回调中 Begin/End 的 SpriteBatch；调用回调时没有活动批次。</summary>
        public SpriteBatch SpriteBatch { get; }
        /// <summary>对应的 Spine 骨骼名称。</summary>
        public string BoneName { get; }
        /// <summary>应用骨骼修正后的绘制位置，尚未应用 TransformMatrix。RT 内不可再减屏幕位置。</summary>
        public Vector2 Position { get; }
        /// <summary>注册时传入的骨骼局部位置修正量，单位为 Spine 模型单位，Y 轴向上。</summary>
        public Vector2 PositionCorrection { get; }
        /// <summary>Begin 时使用此矩阵；普通绘制为视图矩阵，像素 RT 内为单位矩阵。</summary>
        public Matrix TransformMatrix { get; }
        /// <summary>从骨骼局部坐标变换到绘制坐标的矩阵，尚未应用 TransformMatrix。</summary>
        public Matrix BoneToDrawTarget { get; }

        internal SpineBoneDrawContext(GraphicsDevice graphicsDevice, SpriteBatch spriteBatch,
            string boneName, Vector2 position, Vector2 positionCorrection, Matrix boneToDrawTarget, Matrix transformMatrix)
        {
            GraphicsDevice = graphicsDevice;
            SpriteBatch = spriteBatch;
            BoneName = boneName;
            Position = position;
            PositionCorrection = positionCorrection;
            BoneToDrawTarget = boneToDrawTarget;
            TransformMatrix = transformMatrix;
        }
    }

    /// <summary>注册在 SpinePlayer 上的单个骨骼绘制回调；释放播放器时自动失效。</summary>
    public sealed class SpineBoneDrawHandle : IDisposable
    {
        private SpinePlayer owner;
        internal readonly string BoneName;
        internal readonly BoneDrawOrder Order;
        internal readonly Vector2 PositionCorrection;
        internal readonly float DrawRadius;
        internal Action<SpineBoneDrawContext> DrawAction;

        /// <summary>句柄是否已释放，或所属动画播放器是否已释放。</summary>
        public bool IsDisposed => owner == null;

        internal SpineBoneDrawHandle(SpinePlayer owner, string boneName, BoneDrawOrder order,
            Vector2 positionCorrection, Action<SpineBoneDrawContext> drawAction, float drawRadius)
        {
            this.owner = owner;
            BoneName = boneName;
            Order = order;
            PositionCorrection = positionCorrection;
            DrawAction = drawAction;
            DrawRadius = drawRadius;
        }

        /// <summary>取消此回调；可重复调用。</summary>
        public void Dispose()
        {
            SpinePlayer currentOwner = owner;
            if (currentOwner == null) return;
            owner = null;
            DrawAction = null;
            currentOwner.RemoveBoneDraw(this);
        }

        internal void Invalidate()
        {
            owner = null;
            DrawAction = null;
        }
    }

    /// <summary>已解析到插槽绘制边界的自定义骨骼绘制调用。</summary>
    internal readonly struct SpineBoneDrawInvocation
    {
        internal int InsertionIndex { get; }
        internal SpineBoneDrawContext Context { get; }
        internal SpineBoneDrawHandle Handle { get; }

        internal SpineBoneDrawInvocation(int insertionIndex, SpineBoneDrawContext context,
            SpineBoneDrawHandle handle)
        {
            InsertionIndex = insertionIndex;
            Context = context;
            Handle = handle;
        }
    }
}
