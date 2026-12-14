using System;
using CharacterRely.Animation;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.UI;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>选人界面的公共入口。Defaults 在模组卸载时重置，不保存到玩家存档。</summary>
public static class CharacterSelectionUI
{
    public static CharacterSelectionStyle Defaults { get; private set; } = new();

    /// <summary>创建独立界面；浏览不会写存档，只有确认按钮调用 onConfirmed。</summary>
    public static CharacterSelectionState Create(Player player, Action<string> onConfirmed,
        Action onBack, CharacterSelectionStyle style = null)
        => new(player, onConfirmed, onBack, style ?? Defaults);

    internal static void Reset() => Defaults = new();
}

/// <summary>全局样式与扩展入口；在打开界面之前配置。贴图和 Effect 由提供者持有，UI 不释放它们。</summary>
public sealed class CharacterSelectionStyle
{
    public CharacterSelectionTheme Theme { get; set; } = new();
    public CharacterSelectionLayout Layout { get; set; } = new();
    /// <summary>整个选人界面的背景；为空时使用默认深色背景。按比例填满并裁剪。</summary>
    public Asset<Texture2D> BackgroundTexture { get; set; }
    public Color BackgroundTint { get; set; } = Color.White;
    /// <summary>仅作用于背景贴图的 SpriteBatch 像素着色器；没有贴图时输入白色像素。</summary>
    public CharacterSelectionShader BackgroundShader { get; set; }
    /// <summary>背景后、所有控件前的额外绘制。使用已 Begin 的 UI SpriteBatch，不要自行 Begin/End。</summary>
    public Action<SpriteBatch, CharacterSelectionDrawContext> DrawBackgroundOverlay { get; set; }
    /// <summary>替换左侧预览控件。空值使用独立 Spine 播放器；控件应在 OnDeactivate 释放自有资源。</summary>
    public Func<CharacterSelectionModel, UIElement> CreatePreview { get; set; }
    /// <summary>控件构建完成后调用一次，可通过公开控件添加或替换子元素。</summary>
    public Action<CharacterSelectionState> Configure { get; set; }
}

/// <summary>单个角色的选人表现。通过 CharacterRegistry.Register 返回值的 Selection 配置。</summary>
public sealed class CharacterSelectionPresentation
{
    /// <summary>该角色专属背景；为空则使用全局背景。</summary>
    public Asset<Texture2D> BackgroundTexture { get; set; }
    public Color BackgroundTint { get; set; } = Color.White;
    public Color? AccentColor { get; set; }
    public CharacterSelectionShader BackgroundShader { get; set; }
    /// <summary>在自动适配后的缩放上乘此倍率。</summary>
    public float PreviewScale { get; set; } = 1f;
    /// <summary>预览位置修正，单位为 UI 像素。</summary>
    public Vector2 PreviewOffset { get; set; }
    /// <summary>每次创建独立预览时调用，可换动画、隐藏部件；不可释放传入的播放器。</summary>
    public Action<SpinePlayer> ConfigurePreview { get; set; }
    /// <summary>修改某个技能的介绍行，例如添加生命消耗。只在选中技能时调用，不执行技能。</summary>
    public Action<CharacterSelectionSkill, System.Collections.Generic.List<SelectionTextLine>> ModifySkillDescription { get; set; }
}

/// <summary>着色器参数入口。Effect 应事先加载并缓存，回调只设置参数。</summary>
public sealed class CharacterSelectionShader
{
    public Effect Effect { get; set; }
    public Action<Effect, CharacterSelectionDrawContext> SetParameters { get; set; }
}

/// <summary>背景绘制信息；Bounds 使用 UI 坐标，ElapsedSeconds 为本次界面打开后的秒数。</summary>
public readonly record struct CharacterSelectionDrawContext(
    CharacterDefinition Character, Rectangle Bounds, float ElapsedSeconds);

/// <summary>集中管理颜色和字体，所有子控件共用。</summary>
public sealed class CharacterSelectionTheme
{
    public Color Background { get; set; } = new(14, 19, 26);
    public Color Panel { get; set; } = new(23, 30, 39, 240);
    public Color RaisedPanel { get; set; } = new(35, 44, 55);
    public Color Border { get; set; } = new(64, 76, 88);
    public Color Accent { get; set; } = new(230, 66, 61);
    public Color Text { get; set; } = new(238, 240, 238);
    public Color MutedText { get; set; } = new(162, 175, 185);
    public float TextScale { get; set; } = 0.85f;
    public float TitleScale { get; set; } = 1.2f;
}

/// <summary>布局数值集中在这里；可以继承并重写 Arrange 完全替换区域分配。</summary>
public class CharacterSelectionLayout
{
    public float MaxWidth { get; set; } = 1280f;
    public float MaxHeight { get; set; } = 780f;
    public float Margin { get; set; } = 20f;
    public float Gap { get; set; } = 12f;
    public float PreviewWidthRatio { get; set; } = 0.53f;
    public float SkillHeightRatio { get; set; } = 0.37f;
    public float HeaderHeight { get; set; } = 54f;
    public float FooterHeight { get; set; } = 42f;
    public float RosterHeight { get; set; } = 118f;
    public float CharacterCardWidth { get; set; } = 180f;
    public float CharacterCardHeight { get; set; } = 64f;
    public float SkillCardWidth { get; set; } = 145f;
    public float SkillCardHeight { get; set; } = 54f;

    /// <summary>输入为界面的 UI 尺寸；返回相对于界面左上角的矩形，自动适配窗口和 UI 缩放。</summary>
    public virtual CharacterSelectionRegions Arrange(Vector2 available)
    {
        float width = MathF.Min(MaxWidth, MathF.Max(1, available.X - Margin * 2));
        float height = MathF.Min(MaxHeight, MathF.Max(1, available.Y - Margin * 2));
        // 小窗口同时缩短空隙和固定栏，保证角色区与介绍区仍有空间。
        float compact = Math.Clamp(height / 640f, 0.45f, 1f);
        float gap = Gap * compact;
        float header = HeaderHeight * compact;
        float footer = FooterHeight * compact;
        float roster = RosterHeight * compact;
        float x = (available.X - width) * 0.5f;
        float y = (available.Y - height) * 0.5f;
        float mainY = y + header + gap;
        float mainH = MathF.Max(1, height - header - footer - roster - gap * 3);
        float leftW = (width - gap) * Math.Clamp(PreviewWidthRatio, 0.25f, 0.7f);
        float rightX = x + leftW + gap;
        float rightW = width - leftW - gap;
        float skillsH = MathF.Max(1, (mainH - gap) * Math.Clamp(SkillHeightRatio, 0.2f, 0.65f));
        return new(
            Rect(x, y, width, header), Rect(x, mainY, leftW, mainH),
            Rect(rightX, mainY, rightW, skillsH),
            Rect(rightX, mainY + skillsH + gap, rightW, mainH - skillsH - gap),
            Rect(x, mainY + mainH + gap, width, roster),
            Rect(x, y + height - footer, width, footer));
    }

    private static Rectangle Rect(float x, float y, float width, float height)
        => new((int)x, (int)y, Math.Max(1, (int)width), Math.Max(1, (int)height));
}

/// <summary>标题、角色、技能、说明、角色列表和底栏的布局区域。</summary>
public readonly record struct CharacterSelectionRegions(Rectangle Header, Rectangle Preview,
    Rectangle Skills, Rectangle Description, Rectangle Roster, Rectangle Footer);
