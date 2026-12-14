using System;
using CharacterRely.Animation;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>独立 Spine 预览；与游戏玩家实例隔离，可在其他界面复用。</summary>
public sealed class SelectionSpinePreview : UIElement
{
    private readonly CharacterSelectionModel model;
    private CharacterDefinition definition;
    private SpinePlayer preview;
    private float[] boundsBuffer;
    private Vector4 bounds;

    public SelectionSpinePreview(CharacterSelectionModel model)
    {
        this.model = model;
        IgnoresMouseInteraction = true;
        UseImmediateMode = true;
        OverrideSamplerState = SamplerState.LinearClamp;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (!ReferenceEquals(definition, model.Candidate)) ReleasePreview();
        definition = model.Candidate;
        if (definition == null) return;
        if (preview == null)
        {
            preview = definition.Template.CreatePreviewPlayer();
            definition.Selection.ConfigurePreview?.Invoke(preview);
            preview.Update(0);
            preview.Skeleton.GetBounds(out float x, out float y, out float width, out float height, ref boundsBuffer);
            bounds = new(x, y, width, height);
        }
        preview.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
    }

    protected override void DrawSelf(SpriteBatch batch)
    {
        if (preview == null || !CharacterPreviewElement.Fit(bounds, GetDimensions().ToRectangle(),
            out Vector2 position, out float scale)) return;
        var settings = definition.Selection;
        float factor = float.IsFinite(settings.PreviewScale) ? Math.Max(0.01f, settings.PreviewScale) : 1f;
        // 绕脚底中心缩放，倍率变化时仍保持脚底锚点。
        Vector2 anchor = new(GetDimensions().Center().X, GetDimensions().Y + GetDimensions().Height - 4);
        position = anchor + (position - anchor) * factor + settings.PreviewOffset;
        var device = batch.GraphicsDevice;
        var rasterizer = device.RasterizerState;
        var sampler = device.SamplerStates[0];
        Rectangle scissor = device.ScissorRectangle;
        batch.End();
        try { preview.Draw(device, position, scale: scale * factor, viewMatrix: Main.UIScaleMatrix); }
        finally
        {
            device.ScissorRectangle = scissor;
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, sampler,
                DepthStencilState.None, rasterizer, null, Main.UIScaleMatrix);
        }
    }

    public override void OnDeactivate() { ReleasePreview(); base.OnDeactivate(); }

    private void ReleasePreview()
    {
        preview?.Dispose();
        preview = null;
        definition = null;
        boundsBuffer = null;
    }
}
