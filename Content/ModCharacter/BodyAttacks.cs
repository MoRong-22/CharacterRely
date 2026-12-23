using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace CharacterRely.Content.ModCharacter;

public abstract partial class CharacterLib
{
    /// <summary>只处理原版的直接挥击，特殊武器可关闭后自行登记攻击事件。</summary>
    public virtual bool ReplayVanillaAttacks => true;

    public override void MeleeEffects(Item item, Rectangle hitbox)
    {
        if (Bodies?.Recording != true || !ReplayVanillaAttacks || item.ModItem != null || item.noMelee
            || item.damage <= 0 || item.pick > 0 || item.axe > 0 || item.hammer > 0 || item.channel
            || item.useStyle != ItemUseStyleID.Swing || Player.itemAnimation <= 0) return;
        Bodies.RecordSwing(item, hitbox);
    }
}

public sealed partial class BodyManager
{
    private int swingAnimation;
    private long lastSwing = -2;
    private HashSet<(CharacterBody body, int npc)> struck;

    internal void RecordSwing(Item item, Rectangle box)
    {
        Player p = Owner.Player;
        if (lastSwing != Tick && (lastSwing + 1 != Tick || p.itemAnimation >= swingAnimation)) struck = new();
        lastSwing = Tick;
        swingAnimation = p.itemAnimation;
        var hits = struck;
        Point center = p.Center.ToPoint();
        int damage = p.GetWeaponDamage(item), crit = p.GetWeaponCrit(item);
        float knockback = p.GetWeaponKnockback(item);
        DamageClass kind = item.DamageType;
        RecordAttack(body =>
        {
            Rectangle area = box;
            area.Offset(body.Center.ToPoint() - center);
            foreach (NPC npc in Main.ActiveNPCs)
            {
                if (!area.Intersects(npc.Hitbox) || !npc.CanBeChasedBy(p)
                    || !Collision.CanHitLine(body.Center, 1, 1, npc.position, npc.width, npc.height)
                    || !hits.Add((body, npc.whoAmI))) continue;
                p.ApplyDamageToNPC(npc, damage, knockback, body.Direction, Main.rand.Next(100) < crit, kind);
            }
        });
    }
}

/// <summary>只观察玩家物品真正发出的简单飞行攻击。重演不会经过物品入口，也不能回收弹药。</summary>
public sealed class BodyShotRecorder : GlobalProjectile
{
    public override void OnSpawn(Projectile shot, IEntitySource source)
    {
        if (Main.netMode != NetmodeID.SinglePlayer || shot.owner != Main.myPlayer || !shot.friendly
            || shot.damage <= 0 || source is not EntitySource_ItemUse use || use.Entity is not Player p
            || p.whoAmI != shot.owner || use.Item.ModItem != null || use.Item.channel) return;
        if (shot.type is not (ProjectileID.WoodenArrowFriendly or ProjectileID.FireArrow or ProjectileID.FrostburnArrow
            or ProjectileID.UnholyArrow or ProjectileID.JestersArrow or ProjectileID.Bullet or ProjectileID.MeteorShot
            or ProjectileID.PurpleLaser or ProjectileID.WaterBolt or ProjectileID.RubyBolt)) return;
        var owner = p.GetModPlayer<CharacterSelectionPlayer>().SelectedCharacter;
        if (owner?.Bodies?.Recording != true || !owner.ReplayVanillaAttacks) return;
        Vector2 origin = shot.Center - p.Center, velocity = shot.velocity;
        int type = shot.type, damage = shot.damage, crit = shot.CritChance, pierce = shot.ArmorPenetration;
        float knockback = shot.knockBack, a = shot.ai[0], b = shot.ai[1], c = shot.ai[2];
        var kind = shot.DamageType;
        owner.Bodies.RecordAttack(body =>
        {
            int index = Projectile.NewProjectile(p.GetSource_Misc("CharacterBody:Shot"), body.Center + origin,
                velocity, type, damage, knockback, p.whoAmI, a, b, c);
            if ((uint)index >= Main.maxProjectiles) return;
            var copy = Main.projectile[index];
            copy.DamageType = kind;
            copy.CritChance = crit;
            copy.ArmorPenetration = pierce;
            copy.noDropItem = true;
        });
    }
}
