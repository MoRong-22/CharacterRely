using System;
using System.Collections.Generic;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.UI;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>只组装控件与处理确认/返回；数据、布局、绘制、介绍分别在独立模块中。</summary>
public sealed class CharacterSelectionState : UIState
{
    private readonly Action<string> onConfirmed;
    private readonly Action onBack;
    private SelectionPanel header;
    private UIElement footer;
    private SelectionCard confirm;
    private SelectionCard back;
    private bool closing;
    public CharacterSelectionModel Model { get; }
    public CharacterSelectionStyle Style { get; }
    public SelectionPanel PreviewPanel { get; private set; }
    public UIElement Preview { get; private set; }
    public SelectionDescriptionPanel CharacterDescription { get; private set; }
    public SelectionCardGrid SkillGrid { get; private set; }
    public SelectionDescriptionPanel SkillDescription { get; private set; }
    public SelectionCardGrid CharacterGrid { get; private set; }
    public Color Accent => Model.Candidate?.Selection.AccentColor ?? Style.Theme.Accent;

    public CharacterSelectionState(Player player, Action<string> onConfirmed, Action onBack,
        CharacterSelectionStyle style = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        this.onConfirmed = onConfirmed ?? throw new ArgumentNullException(nameof(onConfirmed));
        this.onBack = onBack ?? throw new ArgumentNullException(nameof(onBack));
        Style = style ?? CharacterSelectionUI.Defaults;
        Model = new(CharacterRegistry.Entries, player.GetModPlayer<CharacterSelectionPlayer>().SelectedCharacterId);
        Model.CandidateChanged += RefreshCandidate;
        Model.SkillChanged += RefreshSkill;
    }

    public override void OnInitialize()
    {
        SetPadding(0);
        Append(new SelectionBackground(Model, Style));
        var theme = Style.Theme;
        header = new SelectionPanel(theme, () => Accent, SelectionText.Get("Title")) { LargeTitle = true };
        Append(header);
        PreviewPanel = new SelectionPanel(theme, () => Accent) { OverflowHidden = true };
        Append(PreviewPanel);
        Preview = Style.CreatePreview?.Invoke(Model) ?? new SelectionSpinePreview(Model);
        PreviewPanel.Append(Preview);
        CharacterDescription = new SelectionDescriptionPanel(theme, () => Accent);
        PreviewPanel.Append(CharacterDescription);
        SkillGrid = new SelectionCardGrid(theme, () => Accent, SelectionText.Get("AllSkills"),
            Style.Layout.SkillCardWidth, Style.Layout.SkillCardHeight);
        Append(SkillGrid);
        SkillDescription = new SelectionDescriptionPanel(theme, () => Accent, SelectionText.Get("SkillDetails"));
        Append(SkillDescription);
        CharacterGrid = new SelectionCardGrid(theme, () => Accent, SelectionText.Get("Roster"),
            Style.Layout.CharacterCardWidth, Style.Layout.CharacterCardHeight);
        Append(CharacterGrid);
        var cards = new List<UIElement>();
        foreach (var character in Model.Characters)
            cards.Add(new SelectionCard(theme, () => character.Selection.AccentColor ?? theme.Accent,
                character.Name, () => Model.SelectCharacter(character), character.IconPath)
            {
                IsSelected = () => ReferenceEquals(Model.Candidate, character),
                Subtitle = character.Id == Model.ConfirmedId ? SelectionText.Get("Current") : null
            });
        CharacterGrid.SetCards(cards);
        footer = new UIElement();
        Append(footer);
        back = new SelectionCard(theme, () => Accent, SelectionText.Get("Back"), Back);
        footer.Append(back);
        confirm = new SelectionCard(theme, () => Accent, SelectionText.Get("Confirm"), Confirm)
        {
            IsSelected = () => true,
            IsEnabled = () => Model.Candidate != null
        };
        footer.Append(confirm);
        RefreshCandidate();
        RefreshSkill();
        Style.Configure?.Invoke(this);
    }

    public override void OnActivate() { closing = false; base.OnActivate(); }

    public override void Recalculate()
    {
        base.Recalculate();
        if (footer == null) return;
        var dimensions = GetInnerDimensions();
        var areas = Style.Layout.Arrange(new(dimensions.Width, dimensions.Height));
        SelectionDrawing.Place(header, areas.Header);
        SelectionDrawing.Place(PreviewPanel, areas.Preview);
        SelectionDrawing.Place(SkillGrid, areas.Skills);
        SelectionDrawing.Place(SkillDescription, areas.Description);
        SelectionDrawing.Place(CharacterGrid, areas.Roster);
        SelectionDrawing.Place(footer, areas.Footer);
        int descriptionHeight = Math.Clamp(areas.Preview.Height / 5, 50, 96);
        SelectionDrawing.Place(Preview, new(20, 40, Math.Max(1, areas.Preview.Width - 40),
            Math.Max(1, areas.Preview.Height - descriptionHeight - 54)));
        SelectionDrawing.Place(CharacterDescription, new(10, areas.Preview.Height - descriptionHeight - 10,
            Math.Max(1, areas.Preview.Width - 20), descriptionHeight));
        int buttonWidth = Math.Min(220, areas.Footer.Width / 3);
        SelectionDrawing.Place(back, new(0, 0, buttonWidth, areas.Footer.Height));
        SelectionDrawing.Place(confirm, new(areas.Footer.Width - buttonWidth, 0, buttonWidth, areas.Footer.Height));
        base.Recalculate();
    }

    public override void Update(GameTime gameTime)
    {
        if (Main.keyState.IsKeyDown(Keys.Escape) && Main.oldKeyState.IsKeyUp(Keys.Escape)) { Back(); return; }
        base.Update(gameTime);
    }

    private void RefreshCandidate()
    {
        if (PreviewPanel == null) return;
        var character = Model.Candidate;
        PreviewPanel.Title = character?.Name ?? SelectionText.Get("NoRegisteredCharacters");
        CharacterDescription.SetLines(new[] { new SelectionTextLine(character?.Description ?? string.Empty) });
        var cards = new List<UIElement>();
        foreach (var skill in Model.Skills)
            cards.Add(new SelectionCard(Style.Theme, () => Accent, skill.Name,
                () => Model.SelectSkill(skill), skill.IconPath)
            {
                Subtitle = SelectionText.Get(skill.IsPassive ? "PassiveLabel" : "ActiveLabel"),
                IsSelected = () => ReferenceEquals(Model.SelectedSkill, skill)
            });
        SkillGrid.SetCards(cards);
        SkillGrid.Title = Model.Skills.Count > 0 ? SelectionText.Get("AllSkills") : SelectionText.Get("NoSkills");
    }

    private void RefreshSkill() => SkillDescription?.SetLines(Model.DescribeSkill(Style.Theme));

    /// <summary>提交当前候选的唯一 ID，再回到调用方；不会在浏览时提交。</summary>
    public void Confirm()
    {
        if (closing || Model.Candidate == null) return;
        closing = true;
        onConfirmed(Model.Candidate.Id);
        onBack();
    }

    /// <summary>放弃本次浏览并返回，不改动已确认的角色。</summary>
    public void Back()
    {
        if (closing) return;
        closing = true;
        onBack();
    }
}
