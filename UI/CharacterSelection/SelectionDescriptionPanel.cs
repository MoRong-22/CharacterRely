using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;
using Terraria.UI.Chat;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>可复用的滚动介绍框：分行、独立颜色、富文本；不依赖角色/技能实例。</summary>
public sealed class SelectionDescriptionPanel : SelectionPanel
{
    private readonly UIList list = new() { ListPadding = 8f, ManualSortMethod = _ => { } };
    private readonly UIScrollbar scrollbar = new();

    public SelectionDescriptionPanel(CharacterSelectionTheme theme, Func<Color> accent, string title = null)
        : base(theme, accent, title)
    {
        int top = string.IsNullOrEmpty(title) ? 14 : 36;
        list.Left.Set(16, 0);
        list.Top.Set(top, 0);
        list.Width.Set(-46, 1);
        list.Height.Set(-top - 12, 1);
        Append(list);
        scrollbar.Left.Set(-22, 1);
        scrollbar.Top.Set(top, 0);
        scrollbar.Height.Set(-top - 12, 1);
        Append(scrollbar);
        list.SetScrollbar(scrollbar);
    }

    /// <summary>内容切换时调用；解析与换行均缓存，不在每次绘制时重新解析。</summary>
    public void SetLines(IEnumerable<SelectionTextLine> lines)
    {
        list.Clear();
        foreach (var line in lines)
            list.Add(new WrappedSelectionText(line.Text ?? string.Empty, line.Color ?? Theme.Text,
                Math.Max(0.1f, Theme.TextScale * line.Scale)));
        scrollbar.ViewPosition = 0;
        list.Recalculate();
    }
}

/// <summary>先解析颜色/物品标签，再按文字元素换行，防止截断标签或让连续中文越界。</summary>
internal sealed class WrappedSelectionText : UIElement
{
    private readonly TextSnippet[] source;
    private readonly float scale;
    private readonly List<Run> runs = new();
    private float measuredWidth = -1;
    private readonly record struct Run(TextSnippet[] Snippets, Vector2 Offset);

    internal WrappedSelectionText(string text, Color color, float scale)
    {
        source = ChatManager.ParseMessage(text.Replace("\r\n", "\n"), color).ToArray();
        this.scale = scale;
        Width.Set(0, 1);
        IgnoresMouseInteraction = true;
    }

    public override void Recalculate()
    {
        base.Recalculate();
        float width = Math.Max(1, GetInnerDimensions().Width);
        if (Math.Abs(width - measuredWidth) < 0.5f) return;
        measuredWidth = width;
        Wrap(width);
        base.Recalculate();
    }

    private void Wrap(float width)
    {
        runs.Clear();
        var font = FontAssets.MouseText.Value;
        float x = 0, y = 0, lineHeight = font.LineSpacing * scale;
        float currentHeight = lineHeight;
        void NextLine() { x = 0; y += currentHeight + 2; currentHeight = lineHeight; }

        foreach (var snippet in source)
        {
            Vector2 specialSize = Vector2.Zero;
            if (snippet.UniqueDraw(true, out specialSize, null, Vector2.Zero, snippet.Color, scale * snippet.Scale))
            {
                if (x > 0 && x + specialSize.X > width) NextLine();
                runs.Add(new(new[] { snippet }, new Vector2(x, y)));
                x += specialSize.X;
                currentHeight = Math.Max(currentHeight, specialSize.Y);
                continue;
            }

            var text = new StringBuilder();
            float runX = x;
            void Flush()
            {
                if (text.Length == 0) return;
                runs.Add(new(new[] { new TextSnippet(text.ToString(), snippet.Color, snippet.Scale) }, new(runX, y)));
                text.Clear();
            }
            var chars = StringInfo.GetTextElementEnumerator(snippet.Text);
            while (chars.MoveNext())
            {
                string unit = chars.GetTextElement();
                if (unit == "\n") { Flush(); NextLine(); runX = 0; continue; }
                float nextWidth = font.MeasureString(text.ToString() + unit).X * scale * snippet.Scale;
                if (x > 0 && runX + nextWidth > width)
                {
                    Flush(); NextLine(); runX = 0;
                    if (string.IsNullOrWhiteSpace(unit)) continue;
                    nextWidth = font.MeasureString(unit).X * scale * snippet.Scale;
                }
                text.Append(unit);
                x = runX + nextWidth;
                currentHeight = Math.Max(currentHeight, font.LineSpacing * scale * snippet.Scale);
            }
            Flush();
        }
        Height.Set(y + currentHeight + 4, 0);
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Vector2 position = GetInnerDimensions().Position();
        foreach (var run in runs)
            ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value,
                run.Snippets, position + run.Offset, 0, Vector2.Zero, new Vector2(scale), out _, -1f, 1f);
    }
}
