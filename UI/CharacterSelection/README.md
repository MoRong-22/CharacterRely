# 角色选取 UI 扩展

入口仍在「新建玩家」界面。左侧展示独立 Spine 预览与角色介绍，右侧点击主动/被动技能查看说明，下方选择角色。浏览不会修改玩家；只有点击确认才提交一个角色 ID，再由原版创建流程保存。

## 1. 角色背景、配色与预览

在原有的注册位置保存 `CharacterRegistry.Register` 返回值，**不要重复注册同一个角色**。

```csharp
using CharacterRely.Content.ModCharacter;
using CharacterRely.UI.CharacterSelection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;

// 你的 Mod.Load 或 PostSetupContent：
var definition = CharacterRegistry.Register<MyCharacter>(
    this, "hero", "角色名称", "角色介绍", "MyMod/Assets/HeroIcon");

if (!Main.dedServ)
{
    definition.Selection.BackgroundTexture =
        ModContent.Request<Texture2D>("MyMod/Assets/SelectionBackground");
    definition.Selection.BackgroundTint = Color.White;
    definition.Selection.AccentColor = new Color(240, 90, 45);
    definition.Selection.PreviewScale = 1.1f;
    definition.Selection.PreviewOffset = new Vector2(0, -8);
}
```

背景按比例填满并裁切，不会拉伸。没有专属背景时使用 `CharacterSelectionUI.Defaults.BackgroundTexture`；两者都没设置则使用深色背景。贴图由提供它的模组管理，UI 不销毁 ModContent 资源。

`definition.Selection.ConfigurePreview` 接收新创建的 `SpinePlayer`，可指定预览动画、部件显隐或骨骼设置。它仅在创建预览时调用；不要在此操作实际玩家或释放播放器。切换角色和离开界面会释放 UI 自己创建的播放器。

## 2. 布局与样式

```csharp
var ui = CharacterSelectionUI.Defaults;
ui.Theme.Accent = new Color(230, 66, 61);
ui.Theme.Panel = new Color(23, 30, 39, 240);
ui.Theme.TextScale = 0.85f;
ui.Layout.MaxWidth = 1280;
ui.Layout.MaxHeight = 780;
ui.Layout.PreviewWidthRatio = 0.53f;
ui.Layout.SkillHeightRatio = 0.37f;
ui.Layout.RosterHeight = 118;
ui.Layout.SkillCardWidth = 145;
ui.Layout.SkillCardHeight = 54;
```

在打开页面之前配置。窗口尺寸和 UI 缩放变化会触发重新布局。角色列表和技能列表均自动分列并支持滚动，无固定角色数或技能数上限。全局样式影响所有角色，单个角色的 `Selection` 只影响自己。

需要完全改变分区时，继承 `CharacterSelectionLayout`，重写 `Arrange(Vector2 available)`，返回 `CharacterSelectionRegions`。所有矩形都是 UI 坐标下相对整个页面左上角的区域，不是游戏世界坐标。

## 3. 技能介绍

默认显示注册技能的名字、描述、充能数和冷却；只有角色 `UsesCost` 为 true 才展示 Cost。这里读取静态 `Skill.Info`，不会执行依赖玩家状态的动态消耗。

介绍框沿用 MagicStone 中逐行说明并单独指定颜色的方式，支持长中文换行、滚动、`[c/FF8844:彩色文字]` 和 `[i:1]` 物品图标。

```csharp
definition.Selection.ModifySkillDescription = (skill, lines) =>
{
    // skill.IsPassive 可区分同名 ID 的主动和被动。
    if (!skill.IsPassive && skill.Id == "my_skill")
        lines.Add(new SelectionTextLine("消耗生命：[c/FF8844:50]", Color.OrangeRed));
};
```

`lines` 是本次介绍的独立列表，可以增删或重排。回调在选中技能时调用，不在每帧调用；只读取菜单可用的数据。

独立复用介绍控件：

```csharp
var panel = new SelectionDescriptionPanel(ui.Theme, () => ui.Theme.Accent, "介绍");
panel.Width.Set(400, 0);
panel.Height.Set(260, 0);
panel.SetLines(new[] {
    new SelectionTextLine("技能名称", Color.OrangeRed, 1.2f),
    new SelectionTextLine("第一段介绍\n第二段介绍")
});
// 把 panel Append 到自己的 UIElement。
```

## 4. 背景着色器接口

```csharp
if (!Main.dedServ)
{
    var effect = ModContent.Request<Effect>("MyMod/Effects/SelectionBackground",
        ReLogic.Content.AssetRequestMode.ImmediateLoad).Value;
    definition.Selection.BackgroundShader = new CharacterSelectionShader
    {
        Effect = effect,
        SetParameters = (shader, context) =>
        {
            shader.Parameters["uTime"]?.SetValue(context.ElapsedSeconds);
            shader.Parameters["uSize"]?.SetValue(
                new Vector2(context.Bounds.Width, context.Bounds.Height));
        }
    };
}
```

这里用你自己的已编译 Effect，参数名由你的 shader 决定。Effect 需要兼容 SpriteBatch 的像素着色器绘制；UV 是背景源矩形的 UV。没有背景图时输入白色像素，可用于程序生成背景。UI 会隔离这次 Begin/End 并恢复渲染状态，效果只作用于背景。

`ui.BackgroundShader` 是全局版本，角色专属 shader 优先。`ui.DrawBackgroundOverlay` 可绘制位于背景之上、控件之下的装饰；传入的 SpriteBatch 已开始，不要自行 Begin/End。

需要给角色预览本身做 RT/shader 时，通过 `ui.CreatePreview = model => new YourPreviewElement(model)` 替换预览控件；由该控件管理它自己的 RT 和 shader，并在 `OnDeactivate` 释放自有资源。默认预览不创建额外 RT。

## 5. 自定义控件和其他界面入口

`ui.Configure` 接收构建完毕的 `CharacterSelectionState`，可访问 `PreviewPanel`、`CharacterDescription`、`SkillGrid`、`SkillDescription`、`CharacterGrid` 并追加自定义控件。

`state.Model` 提供候选角色、技能列表、当前查看的技能，以及 `CandidateChanged` / `SkillChanged` 事件。`SelectCharacter` 和 `SelectSkill` 只更新 UI 模型。

其他界面复用整页：

```csharp
var page = CharacterSelectionUI.Create(player,
    onConfirmed: id => { /* 在此处理确认结果 */ },
    onBack: () => { /* 返回你的界面 */ },
    style: new CharacterSelectionStyle());
```

`Create` 返回页面，交给你自己的 `UserInterface.SetState`。是否允许重新选角色、是否写入存档由调用方决定；原版新建玩家入口仍只确认一个角色。

## 模块分工

| 文件 | 责任 |
| --- | --- |
| `Content/ModCharacter/CharacterSelectionUISystem.cs` | 原版新建玩家入口与 Hook 卸载 |
| `CharacterSelectionState.cs` | 组装页面、确认与返回 |
| `CharacterSelectionModel.cs` | 候选角色、技能说明快照、选择事件 |
| `CharacterSelectionStyle.cs` | 样式、布局、角色表现和扩展 API |
| `SelectionControls.cs` | 通用面板、按钮、滚动网格 |
| `SelectionDescriptionPanel.cs` | 独立富文本介绍框与换行缓存 |
| `SelectionSpinePreview.cs` | 独立 Spine 预览及资源释放 |
| `SelectionBackground.cs` | 背景贴图与 shader 绘制 |

全局配置在卸载时重置，防止持有已卸载模组的委托、Effect 或贴图。新增功能优先放在对应模块，通过数据和回调协作。
