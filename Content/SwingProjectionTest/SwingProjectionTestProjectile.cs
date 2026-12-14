using System;
using CharacterRely.SwingHelper;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using SwingWeaponHelper = CharacterRely.SwingHelper.SwingHelper;

namespace CharacterRely.Content.SwingProjectionTest;

/// <summary>单次挥砍示例：剑身网格和手臂共用 DLL 中的 3D 透视投影。</summary>
public sealed class SwingProjectionTestProjectile : ModProjectile
{
    private const int SwingTicks = 22;
    private const float SwingArc = MathHelper.Pi * 0.72f;
    private const float BladeLength = 54f;
    private SwingWeaponHelper helper;
    private int swingFacing = 1;
    private int age;

    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = 10;
        Projectile.height = 10;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.MeleeNoSpeed;
        Projectile.penetrate = -1;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.ownerHitCheck = true;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = 12;
        Projectile.timeLeft = SwingTicks + 2;
    }

    public override bool ShouldUpdatePosition() => false;

    public override void OnSpawn(Terraria.DataStructures.IEntitySource source)
    {
        if (Main.dedServ || (uint)Projectile.owner >= (uint)Main.maxPlayers)
            return;

        Player player = Main.player[Projectile.owner];
        helper = new SwingWeaponHelper(12, 2)
            .SetPlayer(player)
            .SetProj(Projectile)
            .SetTex(TextureAssets.Item[ItemID.CopperShortsword].Value)
            .SetSwingRad(SwingArc)
            .SetProjectionViewDistance(180f)
            .SetProjectionTilt(MathHelper.ToRadians(65f))
            .SetScale(new Vector2(1f, 0.42f));
        helper.SwingUseTime = SwingTicks;
        helper.SetHandlePos(new Vector2(24f, 0f));
        helper.SetSwordPos(new Vector2(BladeLength, 0f));

        Vector2 aim = Projectile.velocity.SafeNormalize(new Vector2(player.direction, 0f));
        swingFacing = aim.X < 0f ? -1 : 1;
        player.ChangeDir(swingFacing);
        helper.PointMouseRad(aim.ToRotation());
    }

    public override void AI()
    {
        if ((uint)Projectile.owner >= (uint)Main.maxPlayers)
        {
            Projectile.Kill();
            return;
        }

        Player player = Main.player[Projectile.owner];
        if (!player.active || player.dead || player.HeldItem.type != ModContent.ItemType<SwingProjectionTestSword>())
        {
            Projectile.Kill();
            return;
        }

        player.ChangeDir(swingFacing);
        Projectile.timeLeft = 2;
        if (helper != null)
        {
            if (helper.Swing())
            {
                Projectile.Kill();
                return;
            }
        }
        else
        {
            UpdateServerHitPosition(player);
        }

        age++;
        if (age > SwingTicks + 1)
            Projectile.Kill();
    }

    private void UpdateServerHitPosition(Player player)
    {
        float progress = MathHelper.Clamp(age / (float)SwingTicks, 0f, 1f);
        progress = 1f - MathF.Pow(1f - progress, 3f);
        float facing = swingFacing;
        float angle = Projectile.velocity.ToRotation() - SwingArc * 0.5f * facing + SwingArc * progress * facing;
        Projectile.Center = player.MountedCenter + Vector2.UnitX.RotatedBy(angle) * BladeLength;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (helper != null)
        {
            helper.DrawTrip(SwingWeaponHelper.SwingEffect.Zero,
                new Color(255, 135, 45) * 0.8f, Main.spriteBatch,
                SwingWeaponHelper.TripTex.Afterimage);
            helper.DrawBlade(Main.spriteBatch);
        }
        return false;
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        if (helper != null)
            return helper.Colliding(targetHitbox);

        Player player = Main.player[Projectile.owner];
        Vector2 direction = (Projectile.Center - player.MountedCenter).SafeNormalize(Vector2.UnitX);
        float collisionPoint = 0f;
        return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
            player.MountedCenter, Projectile.Center + direction * 10f, 14f, ref collisionPoint);
    }
}
