using System;
using System.Collections.Generic;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CharacterRely.Content.SkillSystem;

/// <summary>技能栏装饰上下文。Bounds 使用 UI 坐标，包含全部槽位及其按键标签。</summary>
public readonly record struct SkillBarDrawContext(CharacterLib Character, SpriteBatch SpriteBatch,
    Rectangle Bounds, Matrix TransformMatrix, int HoveredSlot = -1);

/// <summary>角色自定义技能栏样式。只提供布局、绘制与命中，装配和提示逻辑仍由库管理。</summary>
public interface ISkillBarStyle
{
    /// <summary>整个技能栏占用的 UI 尺寸，不含底部留白。</summary>
    Vector2 Size { get; }
    /// <summary>绘制四个槽位。批次进入时已 Begin，离开时应恢复普通 UI 批次。</summary>
    void Draw(SkillBarDrawContext context);
    /// <summary>返回鼠标命中的槽位索引，未命中返回 -1；叠放布局应优先检测顶层。</summary>
    int HitTest(Rectangle bounds, Vector2 mouse);
}

/// <summary>
/// 技能栏通用装饰接口，跟随实际布局，不改变槽位交互。回调时 SpriteBatch 已 Begin；
/// 若切换 shader，结束后须以 TransformMatrix 恢复普通 UI 批次。不可遗留 shader 或修改 RT。
/// </summary>
public static class SkillBarDrawing
{
    private static readonly Dictionary<Type, ISkillBarStyle> styles = new();

    /// <summary>在角色模组 Load 注册；只替换指定角色类型的外观，不影响其他角色。</summary>
    public static void RegisterStyle<TCharacter>(ISkillBarStyle style) where TCharacter : CharacterLib
    {
        ArgumentNullException.ThrowIfNull(style);
        styles[typeof(TCharacter)] = style;
    }

    /// <summary>角色模组 Unload 时解除注册。</summary>
    public static void UnregisterStyle<TCharacter>() where TCharacter : CharacterLib
        => styles.Remove(typeof(TCharacter));

    internal static ISkillBarStyle GetStyle(CharacterLib character)
        => character != null && styles.TryGetValue(character.GetType(), out var style) ? style : null;
    /// <summary>槽位内容之前绘制，适合火焰、光晕和背景；技能栏未绘制时不调用。</summary>
    public static event Action<SkillBarDrawContext> DrawBackground;
    /// <summary>槽位之后、装配菜单之前绘制，适合数值与前景边框。</summary>
    public static event Action<SkillBarDrawContext> DrawForeground;
    internal static void Background(SkillBarDrawContext context) => DrawBackground?.Invoke(context);
    internal static void Foreground(SkillBarDrawContext context) => DrawForeground?.Invoke(context);
    internal static void Reset() { DrawBackground = null; DrawForeground = null; styles.Clear(); }
}
