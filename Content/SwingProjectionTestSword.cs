using CharacterRely.Content.SwingProjectionTest;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace CharacterRely.Content;

/// <summary>用于观察 SwingHelper 透视投影效果的测试短剑。</summary>
public sealed class SwingProjectionTestSword : ModItem
{
    public override string Texture => $"Terraria/Images/Item_{ItemID.CopperShortsword}";

    public override void SetDefaults()
    {
        Item.damage = 20;
        Item.DamageType = DamageClass.MeleeNoSpeed;
        Item.width = 34;
        Item.height = 34;
        Item.useTime = 22;
        Item.useAnimation = 22;
        Item.useStyle = ItemUseStyleID.Swing;
        Item.knockBack = 3f;
        Item.value = 0;
        Item.rare = ItemRarityID.Blue;
        Item.noMelee = true;
        Item.noUseGraphic = true;
        Item.autoReuse = true;
        Item.UseSound = SoundID.Item1;
        Item.shoot = ModContent.ProjectileType<SwingProjectionTestProjectile>();
        Item.shootSpeed = 0f;
    }

    public override bool Shoot(Player player, Terraria.DataStructures.EntitySource_ItemUse_WithAmmo source,
        Microsoft.Xna.Framework.Vector2 position, Microsoft.Xna.Framework.Vector2 velocity,
        int type, int damage, float knockback)
    {
        Microsoft.Xna.Framework.Vector2 aim = (Main.MouseWorld - player.MountedCenter)
            .SafeNormalize(new Microsoft.Xna.Framework.Vector2(player.direction, 0f));
        Projectile.NewProjectile(source, player.MountedCenter, aim, type, damage, knockback, player.whoAmI);
        return false;
    }

    public override void AddRecipes()
        => CreateRecipe().AddIngredient(ItemID.CopperShortsword).Register();
}
