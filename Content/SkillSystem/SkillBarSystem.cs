using System;
using System.Collections.Generic;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.UI;
using Terraria.UI;

namespace CharacterRely.Content.SkillSystem;

/// <summary>屏幕底部的四槽技能栏及 Cost；右键槽位可从角色注册的全部技能中更换装配。</summary>
[Autoload(false)]
public sealed class SkillBarSystem : ModSystem
{
    private UserInterface userInterface;
    private SkillBarState state;
    private GameTime lastUpdate = new();

    public override void Load()
    {
        if (Main.dedServ) return;
        userInterface = new UserInterface();
        state = new SkillBarState();
        userInterface.SetState(state);
    }

    public override void UpdateUI(GameTime gameTime)
    {
        if (state == null) return;
        lastUpdate = gameTime;
        Player player = Main.LocalPlayer;
        state.Character = Main.gameMenu || player == null || !player.active || player.dead
            ? null : SkillKeybindSystem.GetInputCharacter(player);
        if (state.Character != null)
        {
            // 点击派发在 UIState.Update 之前，先应用布局以免使用上一角色的命中区域。
            state.RefreshStyle();
            userInterface.Update(gameTime);
        }
    }

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
        if (index < 0) index = layers.Count;
        layers.Insert(index, new LegacyGameInterfaceLayer("CharacterRely: Skills", () =>
        {
            if (!Main.gameMenu && state?.Character != null) userInterface.Draw(Main.spriteBatch, lastUpdate);
            return true;
        }, InterfaceScaleType.UI));
    }

    public override void Unload()
    {
        SkillBarDrawing.Reset();
        userInterface?.SetState(null);
        userInterface = null;
        state = null;
    }
}

/// <summary>布局跟随游戏 UI 缩放；悬停技能栏时阻止鼠标操作穿透到世界。</summary>
internal sealed class SkillBarState : UIState
{
    internal CharacterLib Character;
    private readonly SkillSlotElement[] slots = new SkillSlotElement[SkillKeybindSystem.SlotCount];
    private UIElement bar;
    private UIPanel picker;
    private CharacterLib pickerCharacter;
    private UIText pickerTitle;
    private int editingSlot = -1;
    internal SkillChoiceElement HoveredChoice;
    internal ISkillBarStyle Style { get; private set; }

    public override void OnInitialize()
    {
        bar = new DecoratedSkillBar(this) { HAlign = 0.5f, VAlign = 1f };
        bar.Width.Set(SkillKeybindSystem.SlotCount * 58f + (SkillKeybindSystem.SlotCount - 1) * 8f, 0f);
        bar.Height.Set(70f, 0f);
        bar.Top.Set(-20f, 0f);
        bar.OnRightClick += (_, _) =>
        {
            if (Style == null) return;
            int slot = Style.HitTest(bar.GetDimensions().ToRectangle(), Main.MouseScreen);
            if ((uint)slot < slots.Length) TogglePicker(slot);
        };
        Append(bar);
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = new SkillSlotElement(this, i);
            slots[i].Left.Set(i * 66f, 0f);
            slots[i].Width.Set(58f, 0f);
            slots[i].Height.Set(70f, 0f);
            bar.Append(slots[i]);
        }
    }

    public override void Update(GameTime gameTime)
    {
        if (picker != null && !ReferenceEquals(Character, pickerCharacter)) ClosePicker();
        base.Update(gameTime);
        if (Character != null && (bar.ContainsPoint(Main.MouseScreen)
            || picker?.ContainsPoint(Main.MouseScreen) == true)) Main.LocalPlayer.mouseInterface = true;
    }

    internal void RefreshStyle()
    {
        ISkillBarStyle next = SkillBarDrawing.GetStyle(Character);
        Vector2 size = next?.Size ?? new Vector2(SkillKeybindSystem.SlotCount * 58f
            + (SkillKeybindSystem.SlotCount - 1) * 8f, 70f);
        bool changed = !ReferenceEquals(Style, next) || bar.Width.Pixels != size.X || bar.Height.Pixels != size.Y;
        Style = next;
        foreach (var slot in slots) slot.IgnoresMouseInteraction = Style != null;
        if (!changed) return;
        bar.Width.Set(size.X, 0f);
        bar.Height.Set(size.Y, 0f);
        if (picker != null) picker.Top.Set(-size.Y - 54f, 0f);
        Recalculate();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (Character == null) return;
        HoveredChoice = null;
        base.Draw(spriteBatch);
        if (Character.UsesCost)
        {
            Rectangle area = bar.GetDimensions().ToRectangle();
            string costText = LibraryText.Get("SkillUI.CostPool", Character.CurrentCost, Math.Max(0, Character.MaxCost));
            if (Character.CostHitsRequired > 0 && Character.CostPerHitReward > 0
                && Character.CurrentCost < Character.MaxCost)
                costText += "  " + LibraryText.Get("SkillUI.CostHits", Character.CostHitProgress, Character.CostHitsRequired);
            Utils.DrawBorderString(spriteBatch, costText, new Vector2(area.Center.X, area.Y - 24f),
                new Color(255, 200, 105), 0.7f, 0.5f);
        }
        if (picker?.ContainsPoint(Main.MouseScreen) == true)
        {
            HoveredChoice?.DrawTooltip();
            return;
        }
        if (Style != null)
        {
            int hovered = Style.HitTest(bar.GetDimensions().ToRectangle(), Main.MouseScreen);
            if ((uint)hovered < slots.Length) slots[hovered].DrawTooltip();
        }
        else foreach (var slot in slots)
            if (slot.IsMouseHovering) { slot.DrawTooltip(); break; }
    }

    /// <summary>右键选定槽位后显示可滚动的完整候选表；不会截掉第四个之后的技能。</summary>
    internal void TogglePicker(int slot)
    {
        if (Character == null) return;
        bool closing = picker != null && editingSlot == slot;
        ClosePicker();
        if (closing) return;
        editingSlot = slot;
        pickerCharacter = Character;
        picker = new UIPanel { HAlign = 0.5f, VAlign = 1f, BackgroundColor = new Color(25, 30, 43, 245) };
        picker.Width.Set(420f, 0f);
        picker.Height.Set(280f, 0f);
        picker.Top.Set(-bar.Height.Pixels - 54f, 0f);
        Append(picker);
        pickerTitle = new UIText(LibraryText.Get("SkillUI.ChooseSlot", slot + 1), 0.7f);
        pickerTitle.Top.Set(2f, 0f);
        picker.Append(pickerTitle);
        var close = new UITextPanel<string>("×", 0.7f);
        close.Width.Set(32f, 0f);
        close.Height.Set(28f, 0f);
        close.HAlign = 1f;
        close.Top.Set(-6f, 0f);
        close.OnLeftClick += (_, _) => ClosePicker();
        picker.Append(close);
        var list = new UIList { ListPadding = 4f, ManualSortMethod = _ => { } };
        list.Top.Set(34f, 0f);
        list.Width.Set(-24f, 1f);
        list.Height.Set(-36f, 1f);
        picker.Append(list);
        var scrollbar = new UIScrollbar();
        scrollbar.Left.Set(-20f, 1f);
        scrollbar.Top.Set(34f, 0f);
        scrollbar.Height.Set(-36f, 1f);
        picker.Append(scrollbar);
        list.SetScrollbar(scrollbar);
        list.Add(new SkillChoiceElement(this, null));
        foreach (Skill skill in Character.Skills) list.Add(new SkillChoiceElement(this, skill));
        Recalculate();
    }

    private void ClosePicker()
    {
        picker?.Remove();
        picker = null;
        pickerCharacter = null;
        editingSlot = -1;
    }

    internal void Choose(Skill skill)
    {
        if (Character?.TryEquipSkill(editingSlot, skill?.Id) == true) ClosePicker();
        else pickerTitle?.SetText(LibraryText.Get("SkillUI.CannotChangeActive"));
    }

    /// <summary>菜单是同级后绘制元素，始终在技能栏装饰上方。</summary>
    private sealed class DecoratedSkillBar(SkillBarState owner) : UIElement
    {
        public override bool ContainsPoint(Vector2 point)
            => owner.Style?.HitTest(GetDimensions().ToRectangle(), point) >= 0
                || (owner.Style == null && base.ContainsPoint(point));

        public override void Draw(SpriteBatch spriteBatch)
        {
            if (owner.Character == null) return;
            Rectangle bounds = GetDimensions().ToRectangle();
            var context = new SkillBarDrawContext(owner.Character, spriteBatch, bounds, Main.UIScaleMatrix,
                owner.picker?.ContainsPoint(Main.MouseScreen) == true ? -1
                    : owner.Style?.HitTest(bounds, Main.MouseScreen) ?? -1);
            SkillBarDrawing.Background(context);
            if (owner.Style != null) owner.Style.Draw(context);
            else base.Draw(spriteBatch);
            SkillBarDrawing.Foreground(context);
        }
    }
}

/// <summary>显示图标、当前/最大充能、剩余 CD 和实际绑定按键；空槽不伪造技能。</summary>
internal sealed class SkillSlotElement : UIElement
{
    private readonly SkillBarState owner;
    private readonly int slot;
    private string iconPath;
    private Asset<Texture2D> icon;

    internal SkillSlotElement(SkillBarState owner, int slot)
    {
        this.owner = owner;
        this.slot = slot;
        OnRightClick += (_, _) => owner.TogglePicker(slot);
    }

    private Skill Skill => owner.Character?.GetEquippedSkill(slot);

    private string KeyName
    {
        get
        {
            if (slot >= SkillKeybindSystem.SlotKeys.Count) return "—";
            var keys = SkillKeybindSystem.SlotKeys[slot].GetAssignedKeys();
            return keys.Count == 0 ? "—" : string.Join(" / ", keys);
        }
    }

    private static string Text(string key, params object[] args)
        => LibraryText.Get("SkillUI." + key, args);

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Skill skill = Skill;
        Rectangle area = GetDimensions().ToRectangle();
        Rectangle box = new(area.X, area.Y, area.Width, 58);
        Texture2D pixel = TextureAssets.MagicPixel.Value;
        Color border = IsMouseHovering ? new Color(255, 215, 130)
            : skill?.IsActive == true ? new Color(255, 165, 70)
            : skill != null && skill.Count > 0 && skill.HasEnoughCost
                ? new Color(115, 160, 200) : new Color(75, 80, 95);
        spriteBatch.Draw(pixel, box, border);
        Rectangle inside = new(box.X + 2, box.Y + 2, box.Width - 4, box.Height - 4);
        spriteBatch.Draw(pixel, inside, new Color(22, 28, 42, 225));

        if (iconPath != skill?.IconPath)
        {
            iconPath = skill?.IconPath;
            icon = null;
            if (!string.IsNullOrWhiteSpace(iconPath))
                ModContent.RequestIfExists(iconPath, out icon, AssetRequestMode.ImmediateLoad);
        }
        if (icon != null)
        {
            Texture2D texture = icon.Value;
            float scale = MathF.Min(46f / texture.Width, 46f / texture.Height);
            spriteBatch.Draw(texture, box.Center.ToVector2(), null, Color.White, 0f,
                texture.Size() * 0.5f, scale, SpriteEffects.None, 0f);
        }
        else
        {
            string label = skill?.Name ?? Text("EmptyShort");
            float scale = MathF.Min(0.65f, 48f / MathF.Max(1f, FontAssets.MouseText.Value.MeasureString(label).X));
            Utils.DrawBorderString(spriteBatch, label, new Vector2(box.Center.X, box.Y + 9),
                skill == null ? Color.Gray : Color.White, scale, 0.5f);
        }

        if (skill != null)
        {
            if (skill.CooldownRemaining > 0)
            {
                float ratio = MathHelper.Clamp(skill.CooldownRemaining / (float)Math.Max(1, skill.Info.CooldownTicks), 0f, 1f);
                int height = (int)MathF.Ceiling(inside.Height * ratio);
                spriteBatch.Draw(pixel, new Rectangle(inside.X, inside.Bottom - height, inside.Width, height),
                    Color.Black * (skill.Count == 0 ? 0.65f : 0.3f));
                Utils.DrawBorderString(spriteBatch, (skill.CooldownRemaining / 60f).ToString("0.0"),
                    new Vector2(box.Center.X, box.Y + 25), Color.White, 0.8f, 0.5f);
            }
            Utils.DrawBorderString(spriteBatch, $"{skill.Count}/{skill.MaxCount}",
                new Vector2(box.Right - 4, box.Bottom - 15), Color.White, 0.6f, 1f);
            if (owner.Character.UsesCost)
                Utils.DrawBorderString(spriteBatch, skill.RequiredCost.ToString(), new Vector2(box.X + 4, box.Bottom - 15),
                    skill.HasEnoughCost ? new Color(255, 200, 105) : Color.IndianRed, 0.6f);
        }
        string key = KeyName;
        float keyScale = MathF.Min(0.6f, 56f / MathF.Max(1f, FontAssets.MouseText.Value.MeasureString(key).X));
        Utils.DrawBorderString(spriteBatch, key, new Vector2(box.Center.X, box.Bottom + 2), Color.White, keyScale, 0.5f);
    }

    /// <summary>所有槽位绘制完以后再绘制说明，避免被后面的槽位盖住。</summary>
    internal void DrawTooltip()
    {
        Main.LocalPlayer.mouseInterface = true;
        Skill skill = Skill;
        string text;
        if (skill == null) text = Text("EmptySlot", slot + 1, KeyName);
        else
        {
            text = $"{skill.Name} [{KeyName}]\n{skill.Description}\n"
                + Text("Charges", skill.Count, skill.MaxCount) + "\n"
                + (owner.Character.UsesCost ? Text("Cost", skill.RequiredCost) + "\n" : string.Empty)
                + Text("RechargeTime", (skill.Info.CooldownTicks / 60f).ToString("0.0")) + "\n"
                + (skill.CooldownRemaining > 0
                    ? Text("Remaining", (skill.CooldownRemaining / 60f).ToString("0.0"))
                    : Text("Ready"));
            if (skill.IsActive) text += "\n" + Text("Active");
            if (!skill.HasEnoughCost) text += "\n" + Text("NotEnoughCost");
        }
        text += "\n" + Text("ChangeHint");
        ShowWrappedTooltip(text);
    }

    internal static void ShowWrappedTooltip(string text)
    {
        string[] lines = Utils.WordwrapString(text, FontAssets.MouseText.Value, 360, 50, out int lastLine);
        UICommon.TooltipMouseText(string.Join("\n", lines, 0, Math.Min(lines.Length, lastLine + 1)));
    }
}

/// <summary>装配候选行；仅引用已有技能实例，点击后不重置技能状态。</summary>
internal sealed class SkillChoiceElement : UIElement
{
    private readonly SkillBarState owner;
    private readonly Skill skill;

    internal SkillChoiceElement(SkillBarState owner, Skill skill)
    {
        this.owner = owner;
        this.skill = skill;
        Width.Set(0f, 1f);
        Height.Set(38f, 0f);
        OnLeftClick += (_, _) => owner.Choose(skill);
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle box = GetDimensions().ToRectangle();
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, box,
            IsMouseHovering ? new Color(75, 85, 108) : new Color(40, 47, 63));
        string text = skill == null ? LibraryText.Get("SkillUI.Unequip")
            : skill.Name + (owner.Character.UsesCost ? "  " + LibraryText.Get("SkillUI.Cost", skill.RequiredCost) : string.Empty)
                + (owner.Character.IsSkillEquipped(skill) ? "  " + LibraryText.Get("SkillUI.Equipped") : string.Empty);
        float scale = MathF.Min(0.68f, (box.Width - 12f) / MathF.Max(1f, FontAssets.MouseText.Value.MeasureString(text).X));
        Utils.DrawBorderString(spriteBatch, text, new Vector2(box.X + 6f, box.Center.Y), Color.White, scale, 0f, 0.5f);
        if (IsMouseHovering) owner.HoveredChoice = this;
    }

    internal void DrawTooltip()
    {
        if (skill == null) return;
        SkillSlotElement.ShowWrappedTooltip(skill.Name + "\n" + skill.Description
            + (owner.Character.UsesCost ? "\n" + LibraryText.Get("SkillUI.Cost", skill.RequiredCost) : string.Empty));
    }
}
