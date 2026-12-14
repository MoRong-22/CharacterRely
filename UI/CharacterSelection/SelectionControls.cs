using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.UI;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>通用硬边面板；颜色来自样式，可供其他菜单复用。</summary>
public class SelectionPanel : UIElement
{
    public CharacterSelectionTheme Theme { get; }
    public Func<Color> Accent { get; set; }
    public string Title { get; set; }
    /// <summary>标题栏可启用大字；普通技能和列表面板保持紧凑标题。</summary>
    public bool LargeTitle { get; set; }

    public SelectionPanel(CharacterSelectionTheme theme, Func<Color> accent, string title = null)
    {
        Theme = theme;
        Accent = accent;
        Title = title;
        SetPadding(0);
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        var box = GetDimensions().ToRectangle();
        SelectionDrawing.Panel(spriteBatch, box, Theme.Panel, Theme.Border);
        SelectionDrawing.Fill(spriteBatch, new(box.X, box.Y, 3, box.Height), Accent());
        if (!string.IsNullOrEmpty(Title))
            SelectionDrawing.Label(spriteBatch, Title, new(box.X + 14, box.Y + 5, box.Width - 28,
                LargeTitle ? box.Height - 10 : 25), Theme.Text, LargeTitle ? Theme.TitleScale : Theme.TextScale);
    }
}

/// <summary>可复用的图标按钮，选中和启用状态由委托提供，不依赖角色或技能类。</summary>
public sealed class SelectionCard : UIElement
{
    private readonly CharacterSelectionTheme theme;
    private readonly Func<Color> accent;
    private readonly Asset<Texture2D> icon;
    public string Label { get; set; }
    public string Subtitle { get; set; }
    public Func<bool> IsSelected { get; set; } = () => false;
    public Func<bool> IsEnabled { get; set; } = () => true;

    public SelectionCard(CharacterSelectionTheme theme, Func<Color> accent, string label, Action clicked,
        string iconPath = null)
    {
        this.theme = theme;
        this.accent = accent;
        Label = label;
        if (!string.IsNullOrWhiteSpace(iconPath))
            ModContent.RequestIfExists(iconPath, out icon, AssetRequestMode.ImmediateLoad);
        OnLeftClick += (_, _) => { if (IsEnabled()) clicked?.Invoke(); };
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        var box = GetDimensions().ToRectangle();
        bool selected = IsSelected();
        bool enabled = IsEnabled();
        Color highlight = accent();
        Color fill = selected ? Color.Lerp(theme.RaisedPanel, highlight, 0.28f) : theme.RaisedPanel;
        if (IsMouseHovering && enabled) fill = Color.Lerp(fill, theme.Text, 0.12f);
        SelectionDrawing.Panel(spriteBatch, box, fill, selected ? highlight : theme.Border);
        // 右上角斜切色标与底部选中线，保持 APEX 风格的硬边、几何分区。
        int cut = Math.Min(12, box.Height / 3);
        for (int i = 0; i < cut; i++)
            SelectionDrawing.Fill(spriteBatch, new(box.Right - cut + i, box.Y + i, cut - i, 1),
                selected ? highlight : theme.Border);
        if (selected) SelectionDrawing.Fill(spriteBatch, new(box.X, box.Bottom - 3, box.Width, 3), highlight);
        int inset = 12;
        if (icon != null)
        {
            int size = Math.Min(40, box.Height - 12);
            var texture = icon.Value;
            float scale = Math.Min((float)size / texture.Width, (float)size / texture.Height);
            spriteBatch.Draw(texture, new Vector2(box.X + 8 + size * 0.5f, box.Center.Y), null, Color.White,
                0f, texture.Size() * 0.5f, scale, SpriteEffects.None, 0f);
            inset = size + 16;
        }
        bool subtitle = !string.IsNullOrWhiteSpace(Subtitle);
        var labelBox = new Rectangle(box.X + inset, box.Y + (subtitle ? 6 : 0), box.Width - inset - 10,
            subtitle ? box.Height / 2 : box.Height);
        SelectionDrawing.Label(spriteBatch, Label, labelBox, enabled ? theme.Text : theme.MutedText, theme.TextScale);
        if (subtitle) SelectionDrawing.Label(spriteBatch, Subtitle,
            new(box.X + inset, box.Y + box.Height / 2, box.Width - inset - 10, box.Height / 2 - 4),
            selected ? highlight : theme.MutedText, theme.TextScale * 0.75f);
    }
}

/// <summary>可滚动、自动分列的按钮区；角色数量、主动技能和被动数量均不写死。</summary>
public sealed class SelectionCardGrid : SelectionPanel
{
    private readonly UIList list = new() { ListPadding = 8f, ManualSortMethod = _ => { } };
    private readonly UIScrollbar scrollbar = new();
    private readonly List<UIElement> cards = new();
    private int columns;
    private float lastWidth;
    public float CardWidth { get; set; }
    public float CardHeight { get; set; }

    public SelectionCardGrid(CharacterSelectionTheme theme, Func<Color> accent, string title,
        float cardWidth, float cardHeight) : base(theme, accent, title)
    {
        CardWidth = cardWidth;
        CardHeight = cardHeight;
        list.Left.Set(12, 0);
        list.Top.Set(34, 0);
        list.Width.Set(-40, 1);
        list.Height.Set(-44, 1);
        Append(list);
        scrollbar.Left.Set(-22, 1);
        scrollbar.Top.Set(34, 0);
        scrollbar.Height.Set(-44, 1);
        Append(scrollbar);
        list.SetScrollbar(scrollbar);
    }

    public void SetCards(IEnumerable<UIElement> elements)
    {
        cards.Clear();
        cards.AddRange(elements);
        columns = 0;
        scrollbar.ViewPosition = 0;
        Recalculate();
    }

    public override void Recalculate()
    {
        base.Recalculate();
        float width = Math.Max(1, list.GetInnerDimensions().Width);
        int nextColumns = Math.Max(1, (int)((width + 8) / (Math.Max(40, CardWidth) + 8)));
        if (nextColumns == columns && Math.Abs(lastWidth - width) < 0.5f) return;
        columns = nextColumns;
        lastWidth = width;
        list.Clear();
        float cardWidth = (width - (columns - 1) * 8) / columns;
        for (int i = 0; i < cards.Count; i += columns)
        {
            var row = new UIElement();
            row.Width.Set(0, 1);
            row.Height.Set(CardHeight, 0);
            for (int j = 0; j < columns && i + j < cards.Count; j++)
            {
                var card = cards[i + j];
                card.Remove();
                card.Left.Set(j * (cardWidth + 8), 0);
                card.Width.Set(cardWidth, 0);
                card.Height.Set(CardHeight, 0);
                row.Append(card);
            }
            list.Add(row);
        }
        list.Recalculate();
    }
}

internal static class SelectionDrawing
{
    internal static void Place(UIElement element, Rectangle box)
    {
        element.Left.Set(box.X, 0); element.Top.Set(box.Y, 0);
        element.Width.Set(box.Width, 0); element.Height.Set(box.Height, 0);
    }

    internal static void Fill(SpriteBatch batch, Rectangle box, Color color)
    {
        if (box.Width > 0 && box.Height > 0) batch.Draw(TextureAssets.MagicPixel.Value, box, color);
    }

    internal static void Panel(SpriteBatch batch, Rectangle box, Color fill, Color border)
    {
        Fill(batch, box, border);
        box.Inflate(-1, -1);
        Fill(batch, box, fill);
    }

    internal static void Label(SpriteBatch batch, string text, Rectangle box, Color color, float scale)
    {
        if (string.IsNullOrEmpty(text) || box.Width <= 0 || box.Height <= 0) return;
        Vector2 size = FontAssets.MouseText.Value.MeasureString(text);
        scale = Math.Min(scale, Math.Min(box.Width / Math.Max(1, size.X), box.Height / Math.Max(1, size.Y)));
        Utils.DrawBorderString(batch, text, new Vector2(box.X, box.Center.Y), color, scale, 0, 0.5f);
    }
}
