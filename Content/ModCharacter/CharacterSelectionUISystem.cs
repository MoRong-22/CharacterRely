using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.States;
using Terraria.ModLoader;
using Terraria.UI;

namespace CharacterRely.Content.ModCharacter;

/// <summary>在原版新建玩家界面添加角色入口，选择结果随新玩家一起保存。</summary>
[Autoload(false)]
public sealed class CharacterSelectionUISystem : ModSystem
{
    public override void Load()
    {
        if (Main.dedServ) return;
        On_UICharacterCreation.ctor += AddSelectionButton;
    }

    public override void Unload()
    {
        if (!Main.dedServ) On_UICharacterCreation.ctor -= AddSelectionButton;
        global::CharacterRely.UI.CharacterSelection.CharacterSelectionUI.Reset();
    }

    private static void AddSelectionButton(On_UICharacterCreation.orig_ctor orig,
        UICharacterCreation self, Player player)
    {
        orig(self, player);
        if (player == null || CharacterRegistry.Entries.Count == 0) return;
        // 原版根容器底部留有空行；入口放在“返回 / 创建”下方，并跟随容器布局。
        foreach (UIElement container in self.Children)
        {
            container.Append(new CharacterSelectionEntryButton(self, player));
            break;
        }
    }

    internal static void Open(UICharacterCreation creationState, Player player)
    {
        if (Main.MenuUI == null || player == null || CharacterRegistry.Entries.Count == 0) return;
        // 此时玩家还没有存档；只确认 ID，由原版“创建”流程统一写入新存档。
        Main.MenuUI.SetState(global::CharacterRely.UI.CharacterSelection.CharacterSelectionUI.Create(player,
            id => player.GetModPlayer<CharacterSelectionPlayer>().SelectCharacter(id),
            () => Main.MenuUI.SetState(creationState)));
    }

}

/// <summary>新建玩家界面的入口；显示该新玩家当前已确认的模组角色。</summary>
internal sealed class CharacterSelectionEntryButton : UIElement
{
    private readonly Player player;

    internal CharacterSelectionEntryButton(UICharacterCreation creationState, Player player)
    {
        this.player = player;
        Width.Set(0f, 1f);
        Height.Set(38f, 0f);
        VAlign = 1f;
        OnLeftClick += (_, _) => CharacterSelectionUISystem.Open(creationState, this.player);
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle box = GetDimensions().ToRectangle();
        Texture2D pixel = TextureAssets.MagicPixel.Value;
        spriteBatch.Draw(pixel, box, IsMouseHovering ? new Color(225, 156, 75) : new Color(91, 111, 142));
        spriteBatch.Draw(pixel, new Rectangle(box.X + 2, box.Y + 2, box.Width - 4, box.Height - 4),
            new Color(26, 31, 45, 235));
        string selectedId = player.GetModPlayer<CharacterSelectionPlayer>().SelectedCharacterId;
        string roleName = CharacterRegistry.TryGet(selectedId, out CharacterDefinition definition)
            ? definition.Name : Text("None");
        string label = Text("CardButton", roleName);
        float scale = MathF.Min(0.72f, (box.Width - 8f) / MathF.Max(1f,
            FontAssets.MouseText.Value.MeasureString(label).X));
        Utils.DrawBorderString(spriteBatch, label, box.Center.ToVector2(), Color.White, scale, 0.5f, 0.5f);
    }

    private static string Text(string key, params object[] args)
        => LibraryText.Get("CharacterSelect." + key, args);
}
