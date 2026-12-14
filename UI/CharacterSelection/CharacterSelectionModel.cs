using System;
using System.Collections.Generic;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;

namespace CharacterRely.UI.CharacterSelection;

/// <summary>选人页的技能说明快照；主动/被动 ID 分开处理，不持有运行中的技能实例。</summary>
public sealed record CharacterSelectionSkill(string Id, string Name, string Description,
    string IconPath, bool IsPassive, int MaxCount = 0, int CooldownTicks = 0, int Cost = 0);

/// <summary>说明中的一段文字；支持换行、[c/FF8844:彩色文本] 和 [i:物品ID]。</summary>
public readonly record struct SelectionTextLine(string Text, Color? Color = null, float Scale = 1f);

/// <summary>只管理候选角色与当前查看的技能，完全不执行技能、不写玩家存档。</summary>
public sealed class CharacterSelectionModel
{
    private readonly List<CharacterSelectionSkill> skills = new();
    private readonly IReadOnlyList<CharacterSelectionSkill> skillView;
    public IReadOnlyList<CharacterDefinition> Characters { get; }
    public IReadOnlyList<CharacterSelectionSkill> Skills => skillView;
    public CharacterDefinition Candidate { get; private set; }
    public CharacterSelectionSkill SelectedSkill { get; private set; }
    public string ConfirmedId { get; }
    public event Action CandidateChanged;
    public event Action SkillChanged;

    public CharacterSelectionModel(IReadOnlyList<CharacterDefinition> characters, string confirmedId)
    {
        Characters = characters ?? throw new ArgumentNullException(nameof(characters));
        ConfirmedId = confirmedId;
        skillView = skills.AsReadOnly();
        foreach (var entry in characters)
            if (entry.Id == confirmedId) { SelectCharacter(entry); return; }
        if (characters.Count > 0) SelectCharacter(characters[0]);
    }

    /// <summary>切换预览并默认选中第一个技能；只能选择本列表中的角色。</summary>
    public void SelectCharacter(CharacterDefinition character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (ReferenceEquals(Candidate, character)) return;
        bool registered = false;
        foreach (var entry in Characters) registered |= ReferenceEquals(entry, character);
        if (!registered) throw new ArgumentException("角色不在本次选人列表中。", nameof(character));
        Candidate = character;
        skills.Clear();
        // 主菜单只读静态 Info，不能调用依赖 Player 的动态消耗或释放条件。
        foreach (var skill in character.Template.Skills)
        {
            var info = skill.Info;
            skills.Add(new(info.Id, info.Name, info.Description, info.IconPath, false,
                info.MaxCount, info.CooldownTicks, info.Cost));
        }
        foreach (var passive in character.Template.PassiveSkills)
            skills.Add(new(passive.Id, passive.Name, passive.Description, passive.IconPath, true));
        SelectedSkill = skills.Count > 0 ? skills[0] : null;
        CandidateChanged?.Invoke();
        SkillChanged?.Invoke();
    }

    /// <summary>只切换说明，不装备或释放技能。</summary>
    public void SelectSkill(CharacterSelectionSkill skill)
    {
        if (skill == null || !skills.Contains(skill) || ReferenceEquals(SelectedSkill, skill)) return;
        SelectedSkill = skill;
        SkillChanged?.Invoke();
    }

    /// <summary>生成可编辑的介绍行；按 MagicStone 说明的方式分行并分别指定颜色。</summary>
    public List<SelectionTextLine> DescribeSkill(CharacterSelectionTheme theme)
    {
        var result = new List<SelectionTextLine>();
        var skill = SelectedSkill;
        if (skill == null)
        {
            result.Add(new(SelectionText.Get("NoSkills"), theme.MutedText));
            return result;
        }
        result.Add(new(SelectionText.Get(skill.IsPassive ? "PassiveLabel" : "ActiveLabel"), theme.MutedText, 0.85f));
        result.Add(new(skill.Name, Candidate.Selection.AccentColor ?? theme.Accent, 1.3f));
        result.Add(new(skill.Description, theme.Text));
        if (!skill.IsPassive)
            result.Add(new(Candidate.Template.UsesCost
                ? SelectionText.Get("SkillStats", skill.MaxCount, (skill.CooldownTicks / 60f).ToString("0.##"), skill.Cost)
                : SelectionText.Get("SkillStatsNoCost", skill.MaxCount, (skill.CooldownTicks / 60f).ToString("0.##")), theme.MutedText, 0.9f));
        Candidate.Selection.ModifySkillDescription?.Invoke(skill, result);
        return result;
    }
}

internal static class SelectionText
{
    internal static string Get(string key, params object[] args) => LibraryText.Get("CharacterSelect." + key, args);
}
