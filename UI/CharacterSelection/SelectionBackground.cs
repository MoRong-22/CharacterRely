using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>背景与 shader 扩展的实际绘制入口，不创建 RT、不影响预览和文字。</summary>
internal sealed class SelectionBackground : UIElement
{
    private readonly CharacterSelectionModel model;
    private readonly CharacterSelectionStyle style;
    private float elapsed;

    internal SelectionBackground(CharacterSelectionModel model, CharacterSelectionStyle style)
    {
        this.model = model;
        this.style = style;
        Width.Set(0, 1); Height.Set(0, 1);
        IgnoresMouseInteraction = true;
        UseImmediateMode = true;
        OverrideSamplerState = SamplerState.LinearClamp;
    }

    public override void OnActivate() { elapsed = 0; base.OnActivate(); }
    public override void Update(GameTime gameTime)
    {
        elapsed += (float)gameTime.ElapsedGameTime.TotalSeconds;
        base.Update(gameTime);
    }

    protected override void DrawSelf(SpriteBatch batch)
    {
        Rectangle box = GetDimensions().ToRectangle();
        SelectionDrawing.Fill(batch, box, style.Theme.Background);
        var presentation = model.Candidate?.Selection;
        var asset = presentation?.BackgroundTexture ?? style.BackgroundTexture;
        var shader = presentation?.BackgroundShader ?? style.BackgroundShader;
        var context = new CharacterSelectionDrawContext(model.Candidate, box, elapsed);
        Color tint = asset == presentation?.BackgroundTexture && asset != null
            ? presentation.BackgroundTint : style.BackgroundTint;
        if (asset != null || shader?.Effect != null)
        {
            var texture = asset?.Value ?? TextureAssets.MagicPixel.Value;
            // 居中 cover，保持图片比例；使用源矩形裁切，不拉伸。
            float cover = System.MathF.Max((float)box.Width / texture.Width, (float)box.Height / texture.Height);
            int w = System.Math.Clamp((int)(box.Width / cover), 1, texture.Width);
            int h = System.Math.Clamp((int)(box.Height / cover), 1, texture.Height);
            var source = new Rectangle((texture.Width - w) / 2, (texture.Height - h) / 2, w, h);
            if (shader?.Effect == null) batch.Draw(texture, box, source, tint);
            else DrawShader(batch, shader, context, texture, box, source, tint);
        }
        style.DrawBackgroundOverlay?.Invoke(batch, context);
    }

    private static void DrawShader(SpriteBatch batch, CharacterSelectionShader shader,
        CharacterSelectionDrawContext context, Texture2D texture, Rectangle box, Rectangle source, Color tint)
    {
        var device = batch.GraphicsDevice;
        var rasterizer = device.RasterizerState;
        var scissor = device.ScissorRectangle;
        var sampler = device.SamplerStates[0];
        batch.End();
        bool begun = false;
        try
        {
            shader.SetParameters?.Invoke(shader.Effect, context);
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, rasterizer, shader.Effect, Main.UIScaleMatrix);
            begun = true;
            batch.Draw(texture, box, source, tint);
        }
        finally
        {
            if (begun) batch.End();
            device.ScissorRectangle = scissor;
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, sampler,
                DepthStencilState.None, rasterizer, null, Main.UIScaleMatrix);
        }
    }
}
