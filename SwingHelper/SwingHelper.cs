using System;
using System.Collections.Generic;
using System.Linq;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.Graphics.CameraModifiers;
using Terraria.Graphics.Effects;
using Terraria.Graphics.Shaders;
using Terraria.ModLoader;
using ReLogic.Content;
using Terraria.GameContent;
using Filters = Terraria.Graphics.Effects.Filters;

namespace CharacterRely.SwingHelper
{
    public class SwingHelper
    {
        public SwingHelper(int index,int catmullScale,bool isBackArm = false)
        {
            SwingUseTime = index;
            StabUseTime = index;
            CatmullScale = catmullScale;
            this.index = index;
            dashMaxTime = index;
            oldPos = new Vector2[index];
            oldHandPos = new Vector2[index];
            oldWorldPos = new Vector2[index];
            oldWorldHandPos = new Vector2[index];
            oldRot = new float[index];
            oldPlayerPos = new  Vector2[index];
            this.isBackArm = isBackArm;
        }
        #region 提供的着色器资源

        // 服务端也会使用挥舞逻辑，不能在类型初始化时读取客户端贴图。
        public static Texture2D lightTex => Main.dedServ ? null : TextureAssets.Extra[98].Value;
        /// <summary>
        /// 消融
        /// </summary>
        public static Effect Dissolve;
        /// <summary>
        /// 内流动
        /// </summary>
        public static Effect Flow;
        /// <summary>
        /// 噪声流动
        /// </summary>
        /// <summary>
        /// 赛博闪烁效果
        /// </summary>
        public static Effect BladeFlicker;
        /// <summary>
        /// /屏幕扭曲效果
        /// </summary>
        public static Asset<Effect> BladeWarp;
        /// <summary>
        /// 沿刀光轨迹的局部空间扭曲
        /// </summary>
        public static Asset<Effect> BladeSlashWarp;
        /// <summary>
        /// 水墨晕染效果
        /// </summary>
        public static Effect BladeInk;
        /// <summary>
        /// 测试用UuU
        /// </summary>
        public static Effect TestFX;
		/// <summary>
		/// 像素化着色器
		/// </summary>
        public static Effect Pixelate;
		/// <summary>
		/// 噪声流动着色器
		/// </summary>
        public static Effect NoiseTrail;

        /// <summary>由使用本库的模组提供，可选的刀光材质贴图。</summary>
        public static Texture2D DissolveNoiseTexture;
        public static Texture2D FlowMapTexture;
        public static Texture2D AfterimageTexture;
        public static Texture2D StreamlineTexture;

        private static bool warpFilterRegistered;
        private static bool slashWarpFilterRegistered;

        /// <summary>注册可选的屏幕扭曲滤镜；调用前先给 BladeWarp 和 BladeSlashWarp 赋值。</summary>
        public static void RegisterSceneFilters()
        {
            if (Main.dedServ) return;
            warpFilterRegistered = false;
            slashWarpFilterRegistered = false;
            if (BladeWarp != null)
            {
                Filters.Scene["CharacterRelyBladeWarp"] = new Filter(
                    new ScreenShaderData(BladeWarp, "Warp"), EffectPriority.VeryHigh);
                Filters.Scene["CharacterRelyBladeWarp"].Load();
                warpFilterRegistered = true;
            }
            if (BladeSlashWarp != null)
            {
                Filters.Scene["CharacterRelyBladeSlashWarp"] = new Filter(
                    new ScreenShaderData(BladeSlashWarp, "SlashWarp"), EffectPriority.VeryHigh);
                Filters.Scene["CharacterRelyBladeSlashWarp"].Load();
                slashWarpFilterRegistered = true;
            }
        }

        internal static void Unload()
        {
            if (!Main.dedServ)
            {
                if (warpFilterRegistered && Filters.Scene["CharacterRelyBladeWarp"].IsActive())
                    Filters.Scene["CharacterRelyBladeWarp"].Deactivate();
                if (slashWarpFilterRegistered && Filters.Scene["CharacterRelyBladeSlashWarp"].IsActive())
                    Filters.Scene["CharacterRelyBladeSlashWarp"].Deactivate();
            }

            Dissolve = Flow = BladeFlicker = BladeInk = TestFX = Pixelate = NoiseTrail = null;
            BladeWarp = BladeSlashWarp = null;
            DissolveNoiseTexture = FlowMapTexture = AfterimageTexture = StreamlineTexture = null;
            warpFilterRegistered = false;
            slashWarpFilterRegistered = false;
        }


        public enum SwingEffect
        {
	        Zero,
	        Dissolve,
	        Flow,
	        Flicker,
	        Warp,
	        SlashWarp,
	        Ink,
	        Test
        }

        public enum TripTex
        {
	        Streamline,
	        Afterimage
        }
        #endregion

        #region 基础的字段及属性
        /// <summary>
        /// 是否为后手
        /// </summary>
        public bool isBackArm;
        /// <summary>
        /// 绑定的弹幕
        /// </summary>
        public Projectile proj;
        /// <summary>
        /// 弹幕贴图
        /// </summary>
        public Texture2D projTexture;
		/// <summary>
		/// 挥舞的额外运行方法
		/// </summary>
        public Action swingAction;
		/// <summary>
		/// 冲刺的额外运行方法
		/// </summary>
        public Action dashAction;
		/// <summary>
		/// 戳刺的额外运行方法
		/// </summary>
        public Action stabAction;
		/// <summary>
		/// 等待的额外运行方法
		/// </summary>
        public Action waitAction;
        /// <summary>
        /// 贴图大小
        /// </summary>
        public Vector2 texSize => projTexture.Size();
        /// <summary>挥动平面沿攻击轴与侧轴的比例；负数按绝对值处理。</summary>
        public Vector2 scale = new Vector2(1,1);
        /// <summary>透视投影视距，越小近大远小越明显；默认 500 个世界像素。</summary>
        public float ProjectionViewDistance { get; private set; } = 500f;
        private float? projectionTiltOverride;
		/// <summary>
		/// 长度倍率
		/// </summary>
        public float lenScale = 1f;
        /// <summary>
        /// 剑体长度
        /// </summary>
        public float Length => (texSize).Length() * lenScale;

        public Vector2 texLength => new Vector2(Length, 0);
        /// <summary>
        /// 手柄位置
        /// </summary>
        public Vector2 handleLength;
        /// <summary>
        /// 剑头位置
        /// </summary>
        public Vector2 swordLength;


        public Vector2 oldHandleLength;
        public Vector2 oldSwordLength;
        /// <summary>
        /// 实际剑方向（SwordAHandCon 算好的，DrawBlade 用它对齐柄）
        /// </summary>
        public float swordRot;
        private float swordWorldRotation;
        private float swordWorldLength;

        /// <summary>
        /// 绑定的玩家
        /// </summary>
        public Player player;
        /// <summary>
        /// 卡肉时间
        /// </summary>
        public float lagTime;
        /// <summary>
        /// 鼠标弧度
        /// </summary>
        public float mouseRad;

        private int swingFacing = 1;
        /// <summary>
        /// 本次挥砍的实际起手世界角度（弧度，不折叠整圈）。</summary>
        public float startRad { get; private set; }
        /// <summary>
        /// 手部弧度
        /// </summary>
        public float armRad;
        /// <summary>
        /// 挥舞总弧度
        /// </summary>
        public float swingRad;
		/// <summary>
		/// 剑朝向
		/// </summary>
        public float swordDir;
		/// <summary>
		/// 当前冲刺时间
		/// </summary>
        public float dashTime;
		/// <summary>
		/// 冲刺所需时间
		/// </summary>
        public float dashMaxTime;
		/// <summary>
		/// 冲刺方向
		/// </summary>
        public float dashRad;
		/// <summary>
		/// 戳刺方向
		/// </summary>
        public float stabRad;
        /// <summary>
        /// 剑柄位置
        /// </summary>
        public Vector2 setoff;
		/// <summary>
		/// 用于保存数据
		/// </summary>
        public Vector2 oldSetoff;
        /// <summary>
        /// 剑体所使用的顶点结构体
        /// </summary>
        public List<Vertex> sword = new List<Vertex>();
        public List<Vertex> trip = new List<Vertex>();
        public Vector2[] swordPos_Draw = new Vector2[4];
        /// <summary>
        /// 剑与手的角度 默认为二者垂直
        /// </summary>
        public float swordRad = MathF.PI / 2;
        /// <summary>
        /// 记录次数/各类动作使用时间
        /// </summary>
        private int index;

        public Vector2 swordScale = new Vector2(1, 1);  // X=剑身长，Y=剑身宽
		/// <summary>
		/// 挥舞所需时间
		/// </summary>
        public int SwingUseTime;
		/// <summary>
		/// 戳刺所需时间
		/// </summary>
		public int StabUseTime;
        /// <summary>
        /// 细分曲线倍数
        /// </summary>
        private int CatmullScale;
        //保存的old信息 -- 剑尖位置 旋转值 手位置 (以及两个世界位置)
        private Vector2[] oldPos;
        private float[] oldRot;
        private Vector2[] oldHandPos;
        private Vector2[] oldWorldPos;
        private Vector2[] oldWorldHandPos;

        private Vector2[] oldPlayerPos;
        #endregion

        #region 专门给部分方法所提供的字段及属性
        /// <summary>
        /// 挥砍时间
        /// </summary>
        public int swingTime;
        /// <summary>
        /// 戳刺时间
        /// </summary>
        public int stabTime;

        /// <summary>
        /// 行进速率
        /// </summary>
        public float walkPhase;
        #endregion

        #region 工具变量
        /// <summary>
        /// 剑柄位置
        /// </summary>
        public Vector2 handlePos;
		/// <summary>
		/// 剑体尾部
		/// </summary>
        public Vector2 swordEnd;
		/// <summary>
		/// 剑体首部
		/// </summary>
        public Vector2 swordHead;
        /// <summary>
        /// 剑尖位置
        /// </summary>
        public Vector2 swordPos;
        /// <summary>
        /// 进度
        /// </summary>
        public float progress;
        /// <summary>
        /// 玩家速度
        /// </summary>
        public float playerX;
        #endregion

        #region 蓄力所需字段
        /// <summary>
        /// 当前蓄力时间
        /// </summary>
        public float Chargetime;
        /// <summary>
        /// 最大蓄力时间
        /// </summary>
        public float MaxChargetime;
        /// <summary>
        /// 最大蓄力比例倍率
        /// </summary>
        public float MaxChargeScale_size;
        /// <summary>
        /// 最大蓄力伤害倍率
        /// </summary>
        public float MaxChargeScale_damage;
        /// <summary>
        /// 蓄力比例
        /// </summary>
        public float ChargeProgress;
        #endregion

        #region 设置挥舞帮助的参数

        public SwingHelper SetStartRad(float startRad, int dir) {
	        mouseRad = startRad;
	        swingFacing = dir;
	        return this;
        }

        public SwingHelper SetHandlePos(Vector2 pos) {
	        handleLength = pos;
	        oldHandleLength = pos;
	        return this;
        }

        public SwingHelper SetSwordPos(Vector2 pos) {
	        swordLength = pos;
	        oldSwordLength = pos;
	        return this;
        }

        public SwingHelper SetSetoff(Vector2 setoff) {
	        this.setoff = setoff;
	        oldSetoff = setoff;
	        return this;
        }

        public SwingHelper SetSwingAction(Action action) {
	        swingAction = action;
	        return this;
        }

        public SwingHelper SetDachAction(Action action) {
	        dashAction = action;
	        return this;
        }

        public SwingHelper SetWaitAction(Action action) {
	        waitAction = action;
	        return this;
        }

        public SwingHelper SetStabAction(Action action) {
	        stabAction = action;
	        return this;
        }
        public SwingHelper SetTex(Texture2D tex)
        {
            projTexture = tex;
            return this;
        }
        public SwingHelper SetPlayer(Player player)
        {
            this.player = player;
            mP = player.GetModPlayer<ModifyScreenPosPlayer>();
            return this;
        }
        public SwingHelper SetProj(Projectile proj)
        {
            this.proj = proj;
            return this;
        }
        public SwingHelper SetSwingRad(float rad)
        {
	        if (rad < 0f)
		        throw new ArgumentOutOfRangeException(nameof(rad));
	        this.swingRad = rad;
            return this;
        }

        /// <param name="scale">X 为攻击轴比例，Y 为侧轴比例；符号不表示旋转方向。</param>
        public SwingHelper SetScale(Vector2 scale)
        {
            // scale 表示投影后的轴向比例，符号由挥动方向控制，不用负缩放镜像。
            this.scale = new Vector2(SafeScale(scale.X), SafeScale(scale.Y));
            return this;
        }

        /// <summary>设置透视相机视距；值必须为有限正数。</summary>
        public SwingHelper SetProjectionViewDistance(float viewDistance)
        {
            if (!float.IsFinite(viewDistance) || viewDistance <= 0f)
                throw new ArgumentOutOfRangeException(nameof(viewDistance));
            ProjectionViewDistance = viewDistance;
            return this;
        }

        /// <summary>覆盖由 SetScale(Vector2) 推导的透视倾斜角，单位为弧度；左右朝向会自动镜像。</summary>
        public SwingHelper SetProjectionTilt(float tiltRadians)
        {
            if (!float.IsFinite(tiltRadians))
                throw new ArgumentOutOfRangeException(nameof(tiltRadians), "倾斜角必须是有限弧度值。");
            projectionTiltOverride = tiltRadians;
            return this;
        }

        /// <summary>恢复由 SetScale(Vector2) 的长短轴比例自动推导倾斜角。</summary>
        public SwingHelper UseScaleProjectionTilt()
        {
            projectionTiltOverride = null;
            return this;
        }

        private static float SafeScale(float value)
            => !float.IsFinite(value) || MathF.Abs(value) < 0.0001f ? 1f : MathF.Abs(value);

        private Vector2 ProjectByScale(Vector2 offset)
            => SwingProjection.ProjectByScale(offset, scale, mouseRad, ProjectionViewDistance,
                swingFacing, projectionTiltOverride);

        private Vector3 ProjectByScaleWithDepth(Vector2 offset)
            => SwingProjection.ProjectByScaleWithDepth(offset, scale, mouseRad,
                ProjectionViewDistance, swingFacing, projectionTiltOverride);

        public SwingHelper SetScale(float scale) {
	        lenScale = scale;
	        swordLength = scale * oldSwordLength;
	        handleLength = scale * oldHandleLength;
	        setoff = scale * oldSetoff;
	        return this;
        }
        public SwingHelper SetcatmullScale(int catmullScale)
        {
            this.CatmullScale = catmullScale;
            return this;
        }

        public SwingHelper SetIndex(int index)
        {
            SwingUseTime = index;
            this.index = index;
            dashMaxTime = index;
            oldPos = new Vector2[index];
            oldHandPos = new Vector2[index];
            oldWorldPos = new Vector2[index];
            oldWorldHandPos = new Vector2[index];
            oldRot = new float[index];
            oldPlayerPos = new Vector2[index];
            return this;
        }

        public SwingHelper ReloadIndex()
        {
            oldPos = new Vector2[index];
            oldHandPos = new Vector2[index];
            oldWorldPos = new Vector2[index];
            oldWorldHandPos = new Vector2[index];
            oldRot = new float[index];
            oldPlayerPos = new Vector2[index];
            return this;
        }

        public SwingHelper ResetTime(int lagtime = 0) {
	        dashTime = 0;
	        swingTime = 0;
	        lagTime = lagtime;
	        stabTime = 0;
	        Chargetime = 0;
	        return this;
        }
        /// <summary>
        /// 保存鼠标朝向
        /// </summary>
        /// <param name="rad"></param>
        public SwingHelper PointMouseRad(float rad)
        {
	        // 非均匀缩放以本次攻击鼠标方向为局部坐标轴，而不是固定世界 X/Y 轴。
	        mouseRad = rad;
	        swingFacing = player.direction;
	        startRad = mouseRad - swingRad * 0.5f * swingFacing;
	        return this;
        }

        private float GetCurrentSwingRotation(RotationHelper.SwingDir swingDir)
        {
            float start;
            RotationHelper.SwingDir direction;
            if (swingFacing == 1)
            {
                start = mouseRad - swingRad / 2f;
                direction = RotationHelper.SwingDir.plus;
            }
            else
            {
                start = mouseRad + swingRad / 2f;
                direction = RotationHelper.SwingDir.minus;
            }

            // Reverse attacks traverse the same arc from its opposite end.
            if (swingDir == RotationHelper.SwingDir.minus)
            {
                start += swingRad * (int)direction;
                direction = (RotationHelper.SwingDir)(-(int)direction);
            }
            startRad = start;
            if (SwingUseTime <= 0)
                return startRad;
            return startRad + swingRad * EaseSwingProgress(swingTime / (float)SwingUseTime) * (int)direction;
        }

        protected virtual float  EaseSwingProgress(float progress) => RotationHelper.EaseOutCubic(progress);

        public SwingHelper SetDashRad(float rad) {
	        dashRad = rad;
	        return this;
        }

        public SwingHelper SetStabRad(float rad) {
	        stabRad = rad;
	        return this;
        }
        #endregion

        public Color GetDominantColor(Texture2D texture) {
	        Color[] pixels = new Color[texture.Width * texture.Height];
	        texture.GetData(pixels);

	        //将颜色存放到字典里面
	        Dictionary<Color, int> colorFrequency = new Dictionary<Color, int>();

	        foreach (Color pixel in pixels) {
		        if (pixel.A > 100) {
			        //RGB颜色为16进制 用这个算法去除重复成分
			        Color simplified = new Color(
				        (byte)(pixel.R / 16 * 16),
				        (byte)(pixel.G / 16 * 16),
				        (byte)(pixel.B / 16 * 16)
			        );

			        if (colorFrequency.ContainsKey(simplified))
				        colorFrequency[simplified]++;
			        else
				        colorFrequency[simplified] = 1;
		        }
	        }

	        // 返回字典里面最多的
	        return colorFrequency.OrderByDescending(x => x.Value).First().Key;
        }

        #region 动作方法
		/// <summary>
        /// 移动时剑的AI
        /// </summary>
        public virtual void Move() {
	        swordDir = 1;
            playerX = Math.Abs(player.velocity.X);
            if (Math.Abs(player.velocity.Y) > 0.01f) {
                armRad = MathHelper.ToRadians(-20f);
                walkPhase = 0f;
            }
            else if (playerX > 0.1f) {
                walkPhase += 0.12f + playerX * 0.04f;
                progress = (MathF.Sin(walkPhase) + 1f) * 0.5f;
                armRad = MathHelper.ToRadians(MathHelper.Lerp(50f, -20f, progress));
            }
            else {
                walkPhase = 0f;
                armRad = 0f;
            }
            // Preserve the idle pose while passing a world-space hand angle.
            float idleHand = armRad + MathF.PI / 2f * player.direction;
            if (player.direction == -1)
                idleHand += MathF.PI;
            SwordAHandCon(-MathF.PI / 2f * player.direction, idleHand,
                texLength.Length(), handleLength.Length(), swordLength.Length());
            proj.rotation = armRad * -player.direction;
        }

        /// <summary>
        /// 蓄力/等待时剑AI
        /// </summary>
        public virtual bool Wait(RotationHelper.SwingDir swingDir = RotationHelper.SwingDir.plus,float swordtohand = 0)
        {

            swordRad = GetCurrentSwingRotation(swingDir);
            swordDir = (int)swingDir;
            SwordAHandCon(swordtohand, swordRad, texLength.Length(), handleLength.Length(), swordLength.Length());
            Chargetime = MathF.Min(Chargetime+1, MaxChargetime);
            ChargeProgress = Chargetime / MaxChargetime;
            if (ChargeProgress >= 1)
	            return true;
            return false;
        }

        public virtual bool Stab(float swordtohand = 0) {
	        scale = new Vector2(1, 1);
	        if (stabTime / (float)StabUseTime < 0.3f) {
		        swordRad = stabRad;
		        swordDir = 1;
		        SwordAHandCon(swordtohand, swordRad, texLength.Length(), handleLength.Length(), swordLength.Length(),
                    true, Player.CompositeArmStretchAmount.None);
	        }
	        else {
		        swordRad = stabRad;
		        swordDir = 1;
		        SwordAHandCon(swordtohand, swordRad, texLength.Length(), handleLength.Length(), swordLength.Length(),
                    true, Player.CompositeArmStretchAmount.Full);
	        }
	        setoff = (1-(stabTime / (float)StabUseTime)) * (oldSetoff * 2);
	        stabAction?.Invoke();
	        if (stabTime / StabUseTime >= 1f) {
		        setoff = oldSetoff;
		        return true;
	        }

	        stabTime++;
	        return false;
        }

        /// <summary>
        /// 基础挥砍
        /// </summary>
        public virtual bool Swing(RotationHelper.SwingDir swingDir = RotationHelper.SwingDir.plus,float swordtohand = 0)
        {
            if (swingTime > SwingUseTime)
            {
	            if (warpFilterRegistered && Filters.Scene["CharacterRelyBladeWarp"].IsActive())
		            Filters.Scene["CharacterRelyBladeWarp"].Deactivate();
	            if (slashWarpFilterRegistered && Filters.Scene["CharacterRelyBladeSlashWarp"].IsActive())
		            Filters.Scene["CharacterRelyBladeSlashWarp"].Deactivate();
	            return true;
            }
            swordRad = GetCurrentSwingRotation(swingDir);
            swordDir = (int)swingDir;
            swingAction?.Invoke();
            SwordAHandCon(swordtohand, swordRad, texLength.Length(), handleLength.Length(), swordLength.Length(),
                true, Player.CompositeArmStretchAmount.Full);
            if (lagTime == 0)
	            swingTime++;
            else
	            lagTime--;
            return false;
        }

        public bool Dash(float Length,RotationHelper.SwingDir swingDir = RotationHelper.SwingDir.plus) {
	        swordRad = GetCurrentSwingRotation(swingDir);
	        swordDir = (int)swingDir;
	        SwordAHandCon(0, swordRad, texLength.Length(), handleLength.Length(), swordLength.Length(),
                false, Player.CompositeArmStretchAmount.Full);
	        SavePlayerPos(player.position + new Vector2(0f, player.gfxOffY));
	        dashAction?.Invoke();
	        Vector2 vector2 = new Vector2(Length, 0).RotatedBy(dashRad);
	        vector2 /= dashMaxTime;
	        player.velocity += vector2;
	        dashTime++;
	        if (dashTime >= dashMaxTime)
		        return true;
	        return false;
        }

        /// <summary>
        /// 剑尖自动跟随对应点位
        /// </summary>
        /// <param name="swordToHand"></param>
        /// <param name="hand"></param>
        public virtual void SwordAHandCon(float swordToHand,float hand,float length,float handleLen,float swordlen,
	        bool savePos = false,Player.CompositeArmStretchAmount armType = Player.CompositeArmStretchAmount.Full)
        {
            // 手臂和剑身必须共用同一变换，否则缩放后会出现手与剑方向不一致。
            Vector2 handDirection = ProjectByScale(Vector2.UnitX.RotatedBy(hand));
            if (handDirection.LengthSquared() < 0.0001f)
                handDirection = Vector2.UnitX.RotatedBy(hand);
            float visualHandRotation = handDirection.ToRotation();

            float rawSwordRotation = hand + swordToHand;

            //复合臂旋转是从下轴测量的，适用于两种方向。
            float armAngle = visualHandRotation - MathF.PI / 2f;
            if (isBackArm) {
	            player.SetCompositeArmBack(true, armType, armAngle);
	            handlePos = player.GetBackHandPosition(armType, armAngle);
            }
            else {
	            player.SetCompositeArmFront(true, armType, armAngle);
	            handlePos = player.GetFrontHandPosition(armType, armAngle);
	            player.heldProj = proj.whoAmI;
            }

            if (!Main.dedServ)
            {
                foreach (var component in player.ModPlayers)
                {
                    if (component is not CharacterLib character || !character.IsSelected || !character.IsDrawEnabled) continue;
                    if (character.TryGetSwingGrip(isBackArm, out Vector2 palm)
                        && float.IsFinite(palm.X) && float.IsFinite(palm.Y)) handlePos = palm;
                    break;
                }
            }
            ProjectFromGrip(handlePos, rawSwordRotation, length, handleLen, swordlen);
            proj.Center = swordPos;
            SwingPlayerOcclusionSystem.Register(this);
            if(savePos)
                SavePos(swordHead, swordRot, swordEnd);
        }

        /// <summary>以已解算的掌心为支点投影刀身，可单独供骨骼武器使用。无需弹幕，不写入原版手臂。</summary>
        public void ProjectFromGrip(Vector2 palm, float rotation, float length, float handleLen, float swordLen)
        {
            Vector2 axis = Vector2.UnitX.RotatedBy(rotation);
            Vector2 projected = ProjectByScale(axis);
            handlePos = palm;
            swordPos = palm + ProjectByScale(axis * length);
            swordEnd = palm + ProjectByScale(axis * handleLen);
            swordHead = palm + ProjectByScale(axis * swordLen);
            swordRot = (projected.LengthSquared() < 0.0001f ? axis : projected).ToRotation();
            swordWorldRotation = rotation;
            swordWorldLength = length;
        }

        #endregion

        #region 材质选择
		/// <summary>
        /// 水墨蔓延半径（Ink 效果用，每帧涨大）
        /// </summary>
        private float inkSpread;
        private float time => (float)Main.timeForVisualEffects * 0.05f;

        public void ApplyShader(SwingEffect effect) {
	        Matrix projection = Matrix.CreateOrthographicOffCenter(0f, Main.screenWidth, Main.screenHeight, 0f, 0f, 1f);
	        projection = Main.GameViewMatrix.ZoomMatrix * projection;

	        switch (effect) {
		        case SwingEffect.Zero:
			        break;
		        case SwingEffect.Dissolve:
			        if (Dissolve == null || DissolveNoiseTexture == null) break;
			        Dissolve.Parameters["uTransform"].SetValue(projection);
			        Dissolve.Parameters["uTime"].SetValue(time);
			        Dissolve.Parameters["uDissolve"].SetValue(0.3f);
			        Dissolve.Parameters["uNoiseScale"].SetValue(2.0f);
			        Main.graphics.GraphicsDevice.Textures[1] = DissolveNoiseTexture;
			        Dissolve.CurrentTechnique.Passes[0].Apply();
			        break;
		        case SwingEffect.Flow:
			        if (Flow == null || FlowMapTexture == null) break;
			        Flow.Parameters["uTransform"].SetValue(projection);
			        Flow.Parameters["uTime"].SetValue(time);
			        Flow.Parameters["uFlowSpeed"].SetValue(0.5f); // 流动速度
			        // slot 1 = 流动贴图（uImage1），slot 0 由外层设为蒙版
			        Main.graphics.GraphicsDevice.Textures[1] = FlowMapTexture;
			        Flow.CurrentTechnique.Passes[0].Apply();
			        break;
		        case SwingEffect.Flicker:
			        if (BladeFlicker == null) break;
			        BladeFlicker.Parameters["uTransform"].SetValue(projection);
			        BladeFlicker.Parameters["uTime"].SetValue((float)Main.GlobalTimeWrappedHourly);
			        BladeFlicker.Parameters["uIntensity"].SetValue(0.5f);
			        BladeFlicker.CurrentTechnique.Passes[0].Apply();
			        break;
		        case SwingEffect.Ink:
			        if (BladeInk == null) break;
			        BladeInk.Parameters["uTransform"].SetValue(projection);
			        BladeInk.Parameters["uTime"].SetValue((float)Main.GlobalTimeWrappedHourly);


			        BladeInk.Parameters["uInkColor"].SetValue(new Vector3(0.12f, 0.28f, 0.22f));

			        BladeInk.Parameters["uWashColor"].SetValue(new Vector3(0.85f, 0.95f, 0.85f));

			        BladeInk.Parameters["uAccentColor"].SetValue(new Vector3(0.90f, 0.20f, 0.20f));

			        BladeInk.Parameters["uSpreadPos"].SetValue(new Vector2(0f, 0.5f));
			        inkSpread += 0.02f;
			        if (inkSpread > 1.4f)
				        inkSpread = 0f;
			        BladeInk.Parameters["uSpreadRadius"].SetValue(inkSpread);
			        BladeInk.Parameters["uDry"].SetValue(Math.Min(inkSpread * 0.5f, 0.8f)); // 内部逐渐干涸

			        BladeInk.CurrentTechnique.Passes[0].Apply();
			        break;
		        case SwingEffect.Warp:
			        if (!warpFilterRegistered) break;
			        var warpShader = Filters.Scene["CharacterRelyBladeWarp"].GetShader();
			        warpShader.UseOpacity(0.7f); // 整体强度
			        var center = (swordPos - Main.screenPosition)
			                     / new Vector2(Main.screenWidth, Main.screenHeight);
			        warpShader.Shader.Parameters["uCenter"].SetValue(center); // 扭曲中心（归一化 UV）
			        warpShader.Shader.Parameters["uRadius"].SetValue(0.18f); // 半径
			        warpShader.Shader.Parameters["uStrength"].SetValue(0.02f); // 扭曲量
			        Filters.Scene.Activate("CharacterRelyBladeWarp", Main.LocalPlayer.Center);
			        break;
		        case SwingEffect.SlashWarp:
			        if (!slashWarpFilterRegistered) break;
			        // 将刀光历史位置转换为屏幕 UV，Shader 对这些刀身截面取并集。
			        var slashShader = Filters.Scene["CharacterRelyBladeSlashWarp"].GetShader();
			        int segmentCount = Math.Min(index, 16);
			        Vector4[] segments = new Vector4[16];
			        Vector2 screenSize = new Vector2(Main.screenWidth, Main.screenHeight);
			        for (int n = 0; n < segmentCount; n++)
			        {
				        Vector2 hand = oldHandPos[n] / screenSize;
				        Vector2 tip = oldPos[n] / screenSize;
				        segments[n] = new Vector4(hand.X, hand.Y, tip.X, tip.Y);
			        }
			        slashShader.Shader.Parameters["uSegments"].SetValue(segments);
			        slashShader.Shader.Parameters["uSegmentCount"].SetValue(segmentCount);
			        slashShader.Shader.Parameters["uWidth"].SetValue(32f / Main.screenHeight);
			        slashShader.Shader.Parameters["uStrength"].SetValue(0.018f);
			        slashShader.Shader.Parameters["uChromatic"].SetValue(0.006f);
			        slashShader.UseOpacity(0.9f);
			        Filters.Scene.Activate("CharacterRelyBladeSlashWarp", Main.LocalPlayer.Center);
			        break;
		        case SwingEffect.Test:
			        if (TestFX == null) break;
			        var fx = TestFX;
			        fx.Parameters["uTransform"].SetValue(projection);
			        fx.CurrentTechnique.Passes["Base"].Apply();
			        break;
	        }
        }

        public void TexChance(TripTex tex) {
	        switch (tex) {
		        case TripTex.Afterimage:
			        Main.graphics.GraphicsDevice.Textures[0] = AfterimageTexture ?? lightTex;
			        break;
		        case TripTex.Streamline:
			        Main.graphics.GraphicsDevice.Textures[0] = StreamlineTexture ?? lightTex;
			        break;
	        }//贴图选择
        }
        #endregion

        #region 绘制
        private readonly SwingBladePoint[] bladeCorners = new SwingBladePoint[4];
        private readonly Vertex[] bladeVertices = new Vertex[SwingBladeMesh.MaxVertices];
        private ulong behindBladeFrame = ulong.MaxValue;

        /// <summary>绘制前段刀身；后段未在本帧提交时，保留完整刀身。</summary>
        public virtual void DrawBlade(SpriteBatch sb, bool handPlayerDir = true)
        {
            GetProjectedBladeCorners(bladeCorners);
            swordPos_Draw[0] = bladeCorners[0].Screen;
            swordPos_Draw[1] = bladeCorners[2].Screen;
            swordPos_Draw[2] = bladeCorners[1].Screen;
            swordPos_Draw[3] = bladeCorners[3].Screen;

            ulong frame = SwingPlayerOcclusionSystem.DrawFrame;
            // 后景没有真正提交到 GPU 时，完整绘制刀身，不能单凭 Z<0 就让它消失。
            bool behindDrawn = behindBladeFrame == frame;
            int count = SwingBladeMesh.Build(bladeCorners, bladeVertices, behindDrawn ? true : null);
            sword.Clear();
            for (int i = 0; i < count; i++) sword.Add(bladeVertices[i]);
            sb.End();
            try
            {
                SwingBladeRenderer.Draw(Main.instance.GraphicsDevice, projTexture, bladeVertices, count,
                    Main.GameViewMatrix.TransformationMatrix);
            }
            finally
            {
                // 持有弹幕是在玩家层中绘制的；恢复世界矩阵与即时绘制，后续手臂层才能正常盖住握柄。
                sb.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, Main.DefaultSamplerState,
                    DepthStencilState.None, RasterizerState.CullNone, null,
                    Main.GameViewMatrix.TransformationMatrix);
            }
        }

        internal void DrawBehindPlayerBlade(Matrix view, ulong frame)
        {
            // 普通弹幕阶段的兜底绘制不能阻止这里补交后段，否则手持层还会整刀重画。
            // 只阻止同一帧重复提交后段；后续 DrawBlade 一律根据实际提交结果裁剪。
            if (behindBladeFrame == frame || projTexture == null)
                return;
            GetProjectedBladeCorners(bladeCorners);
            int count = SwingBladeMesh.Build(bladeCorners, bladeVertices, false);
            if (count == 0) return;
            SwingBladeRenderer.Draw(Main.instance.GraphicsDevice, projTexture, bladeVertices, count, view);
            behindBladeFrame = frame;
        }

        private void GetProjectedBladeCorners(Span<SwingBladePoint> corners)
        {
            Vector2 axis = Vector2.UnitX.RotatedBy(swordWorldRotation);
            Vector2 setoffOffset = setoff.RotatedBy(swordWorldRotation);
            Vector2 halfPos = axis * (swordWorldLength * 0.5f);
            Vector2 halfWidth = new Vector2(-halfPos.Y, halfPos.X);

            SwingBladePoint Project(Vector2 local, Vector2 uv)
            {
                Vector3 point = ProjectByScaleWithDepth(setoffOffset + local);
                Vector2 screen = handlePos + new Vector2(point.X, point.Y) - Main.screenPosition;
                // 透视除法后的屏幕边必须用 Z/W 求交；直接线性插值原始 Z 会把交点移偏。
                float w = Math.Max(0.05f, 1f - point.Z / ProjectionViewDistance);
                return new SwingBladePoint(screen, point.Z / w, uv);
            }

            corners[0] = Project(halfPos - halfWidth * player.direction * swordDir, Vector2.Zero);
            corners[1] = Project(Vector2.Zero, Vector2.UnitY);
            corners[2] = Project(axis * swordWorldLength, Vector2.UnitX);
            corners[3] = Project(halfPos + halfWidth * player.direction * swordDir, Vector2.One);
        }
		/// <summary>
		/// 绘制戳刺光效(大粪来的)
		/// </summary>
		/// <param name="sb"></param>
		/// <param name="lightcolor"></param>
		/// <param name="scale"></param>
        public virtual void DrawStabLight(SpriteBatch sb,Color lightcolor,Vector2 scale ) {
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, BlendState.Additive,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        Vector2 orig = lightTex.Size() / 2;

	        sb.Draw(lightTex,swordHead - Main.screenPosition,null,lightcolor,swordRot + MathF.PI/2
		        ,lightTex.Size()/2,scale ,SpriteEffects.None,0);
	        sb.End();
	        sb.Begin();
        }

        public virtual void DrawStabLight(SpriteBatch sb,Color lightcolor,Vector2 scale,Texture2D lightTex,float rot,SpriteEffects spriteEffects =  SpriteEffects.None) {
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, BlendState.Additive,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        Vector2 orig = lightTex.Size() / 2;

	        sb.Draw(lightTex,swordHead - Main.screenPosition,null,lightcolor,swordRot + MathF.PI/2 + rot
		        ,lightTex.Size()/2,scale ,spriteEffects,0);
	        sb.End();
	        sb.Begin();
        }

        /// <summary>
        /// 绘制刀光拖尾
        /// </summary>
        public virtual void DrawTrip(SwingEffect en, Color Tripcolor, SpriteBatch sb,TripTex tex = TripTex.Streamline)
        {
	        trip.Clear();
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length-1; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue ;
			        float progress = i / (float)TriphandPos.Length;
			        trip.Add(new Vertex(TriphandPos[i] - Main.screenPosition, new Vector3(progress, 0, 0), Tripcolor));
			        trip.Add(new Vertex(TripswordPos[i] - Main.screenPosition, new Vector3(progress, 1, 0), Tripcolor));
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length-1; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue ;
			        float progress = i / (float)TriphandPos.Length;
			        trip.Add(new Vertex(TriphandPos[i] , new Vector3(progress, 0, 0), Tripcolor));
			        trip.Add(new Vertex(TripswordPos[i], new Vector3(progress, 1, 0), Tripcolor));
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, BlendState.Additive,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        ApplyShader(en);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        TexChance(tex);
	        if (trip.Count >= 3)
		        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, trip.ToArray(), 0,
			        trip.Count - 2);
	        sb.End();
	        sb.Begin();
        }

        public virtual void DrawTrip(SwingEffect en, Color Tripcolor, SpriteBatch sb,Texture2D tex, BlendState blendState = null) {
	        blendState ??= BlendState.Additive;
	        trip.Clear();
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length-1; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue ;
			        float progress = i / (float)TriphandPos.Length;
			        trip.Add(new Vertex(TriphandPos[i] - Main.screenPosition, new Vector3(progress, 0, 0), Tripcolor));
			        trip.Add(new Vertex(TripswordPos[i] - Main.screenPosition, new Vector3(progress, 1, 0), Tripcolor));
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length-1; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue ;
			        float progress = i / (float)TriphandPos.Length;
			        trip.Add(new Vertex(TriphandPos[i] , new Vector3(progress, 0, 0), Tripcolor));
			        trip.Add(new Vertex(TripswordPos[i], new Vector3(progress, 1, 0), Tripcolor));
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate,blendState,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        ApplyShader(en);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        Main.graphics.GraphicsDevice.Textures[0] = tex;
	        if (trip.Count >= 3)
		        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, trip.ToArray(), 0,
			        trip.Count - 2);
	        sb.End();
	        sb.Begin();
        }
		/// <summary>
		/// 绘制弯刀拖尾
		/// </summary>
		/// <param name="en"></param>
		/// <param name="Tripcolor"></param>
		/// <param name="sb"></param>
        public virtual void DrawTrip(SwingEffect en, Color[] Tripcolor, SpriteBatch sb,TripTex tex =  TripTex.Streamline,BlendState blendState = null)
        {
	        blendState ??= BlendState.Additive;
	        trip.Clear();
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length-1; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue ;
			        float progress = i / (float)TriphandPos.Length;
			        trip.Add(new Vertex(TriphandPos[i] - Main.screenPosition, new Vector3(progress, 0, 0), Tripcolor[0]));
			        trip.Add(new Vertex(TripswordPos[i] - Main.screenPosition, new Vector3(progress, 1, 0), Tripcolor[1]));
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length-1; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue ;
			        float progress = i / (float)TriphandPos.Length;
			        trip.Add(new Vertex(TriphandPos[i] , new Vector3(progress, 0, 0), Tripcolor[0]));
			        trip.Add(new Vertex(TripswordPos[i], new Vector3(progress, 1, 0), Tripcolor[1]));
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, blendState,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        ApplyShader(en);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        TexChance(tex);
	        if (trip.Count >= 3)
		        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, trip.ToArray(), 0,
			        trip.Count - 2);
	        sb.End();
	        sb.Begin();
        }

        public virtual void DrawTrip(SwingEffect en, Color Tripcolor, SpriteBatch sb,float rot,int point = 16,TripTex tex = TripTex.Afterimage,BlendState blendState = null)
        {
	        blendState ??= BlendState.Additive;
	        trip.Clear();
	        List<Vertex>[] tripPos = new List<Vertex>[point-1];
	        for (int j = 0; j < point-1; j++) {
		        tripPos[j] = new List<Vertex>();
	        }
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j] - Main.screenPosition,new Vector3(progress,progress2,0),Tripcolor));
				        tripPos[m].Add(new Vertex(a[j+1] - Main.screenPosition,new Vector3(progress,progress3,0),Tripcolor));
			        }
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j],new Vector3(progress,progress2,0),Tripcolor));
				        tripPos[m].Add(new Vertex(a[j+1],new Vector3(progress,progress3,0),Tripcolor));
			        }
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, blendState,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        ApplyShader(en);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        TexChance(tex);
	        for (int i = 0; i < point-1; i++) {
		        if (tripPos[i].Count > 3) {
			        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, tripPos[i].ToArray(), 0,
				        tripPos[i].Count - 2);
		        }
	        }
	        sb.End();
	        sb.Begin();
        }

        public virtual void DrawTrip(SwingEffect en, Color[] Tripcolor, SpriteBatch sb,float rot,int point = 16,TripTex tex = TripTex.Afterimage,BlendState blendState = null) {
	        blendState ??= BlendState.Additive;
	        trip.Clear();
	        List<Vertex>[] tripPos = new List<Vertex>[point-1];
	        for (int j = 0; j < point-1; j++) {
		        tripPos[j] = new List<Vertex>();
	        }
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j] - Main.screenPosition,new Vector3(progress,progress2,0),Tripcolor[0]));
				        tripPos[m].Add(new Vertex(a[j+1] - Main.screenPosition,new Vector3(progress,progress3,0),Tripcolor[1]));
			        }
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j],new Vector3(progress,progress2,0),Tripcolor[0]));
				        tripPos[m].Add(new Vertex(a[j+1],new Vector3(progress,progress3,0),Tripcolor[1]));
			        }
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, blendState,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        ApplyShader(en);
	        TexChance(tex);
	        for (int i = 0; i < point-1; i++) {
		        if (tripPos[i].Count > 3) {
			        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, tripPos[i].ToArray(), 0,
				        tripPos[i].Count - 2);
		        }
	        }
	        sb.End();
	        sb.Begin();
        }

        public virtual void DrawTrip(SwingEffect en, Color[] Tripcolor, SpriteBatch sb, float rot, Texture2D tex,
	        int point = 16, BlendState blendState = null) {
	        blendState ??= BlendState.Additive;
	        trip.Clear();
	        List<Vertex>[] tripPos = new List<Vertex>[point-1];
	        for (int j = 0; j < point-1; j++) {
		        tripPos[j] = new List<Vertex>();
	        }
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j] - Main.screenPosition,new Vector3(progress,progress2,0),Tripcolor[0]));
				        tripPos[m].Add(new Vertex(a[j+1] - Main.screenPosition,new Vector3(progress,progress3,0),Tripcolor[1]));
			        }
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j],new Vector3(progress,progress2,0),Tripcolor[0]));
				        tripPos[m].Add(new Vertex(a[j+1],new Vector3(progress,progress3,0),Tripcolor[1]));
			        }
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, blendState,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        ApplyShader(en);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        Main.graphics.GraphicsDevice.Textures[0] = tex;
	        for (int i = 0; i < point-1; i++) {
		        if (tripPos[i].Count > 3) {
			        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, tripPos[i].ToArray(), 0,
				        tripPos[i].Count - 2);
		        }
	        }
	        sb.End();
	        sb.Begin();
        }

	    public virtual void DrawTrip(SwingEffect en, Color Tripcolor, SpriteBatch sb,float rot,Texture2D tex,int point = 16,BlendState blendState = null) {
		    blendState ??= BlendState.Additive;
	        trip.Clear();
	        List<Vertex>[] tripPos = new List<Vertex>[point-1];
	        for (int j = 0; j < point-1; j++) {
		        tripPos[j] = new List<Vertex>();
	        }
	        if (mP.modifyScreenPos) {
		        GetCatmullPos(oldWorldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldWorldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j] - Main.screenPosition,new Vector3(progress,progress2,0),Tripcolor));
				        tripPos[m].Add(new Vertex(a[j+1] - Main.screenPosition,new Vector3(progress,progress3,0),Tripcolor));
			        }
		        }
	        }
	        else {
		        GetCatmullPos(oldHandPos, out Vector2[] TriphandPos);
		        GetCatmullPos(oldPos, out Vector2[] TripswordPos);
		        for (int i = 0; i < TriphandPos.Length; i++)
		        {
			        if (TriphandPos[i] == Vector2.Zero)
				        continue;
			        List<Vector2> a;
			        if (player.direction == 1)
				        a = CircularArcPoints(TripswordPos[i] , TriphandPos[i]
					        , 300,point);
			        else
				        a = CircularArcPoints(TriphandPos[i]
					        , TripswordPos[i] , 300,point);
			        float progress = i / (float)TriphandPos.Length;
			        for (int j=0,m=-1;j<a.Count-1;j++) {
				        float progress2 = player.direction==-1? j / (float)a.Count: 1-(j / (float)a.Count);
				        float progress3 =  player.direction==-1? (j+1) / (float)a.Count: 1-((j+1) / (float)a.Count);
				        m += 1;
				        tripPos[m].Add(new Vertex(a[j],new Vector3(progress,progress2,0),Tripcolor));
				        tripPos[m].Add(new Vertex(a[j+1],new Vector3(progress,progress3,0),Tripcolor));
			        }
		        }
	        }
	        sb.End();
	        sb.Begin(SpriteSortMode.Immediate, blendState,
		        SamplerState.AnisotropicClamp, DepthStencilState.None,
		        RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
	        ApplyShader(en);
	        Main.graphics.GraphicsDevice.RasterizerState = RasterizerState.CullNone;
	        Main.graphics.GraphicsDevice.Textures[0] = tex;
	        for (int i = 0; i < point-1; i++) {
		        if (tripPos[i].Count > 3) {
			        Main.graphics.GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, tripPos[i].ToArray(), 0,
				        tripPos[i].Count - 2);
		        }
	        }
	        sb.End();
	        sb.Begin();
        }

	    public void DrawPlayer(SpriteBatch sb) {
		    // 投射物 PreDraw 不能嵌套调用玩家渲染器，只提交残影数据，实际绘制由 ModPlayer.DrawPlayer 完成。
		    player.GetModPlayer<PlayerAfterimageDrawPlayer>().QueueAfterimages(oldPlayerPos, index, 0.5f);
	    }

        #endregion

        #region 攻击特殊效果 -- 卡肉/视线追踪/屏幕抖动......
        /// <summary>
        /// 碰撞点
        /// </summary>
        public float point;

        /// <summary>
        /// 判断碰撞方法
        /// </summary>
        /// <param name="targetHitbox">目标碰撞箱</param>
        /// <returns></returns>
        public bool Colliding(Rectangle targetHitbox)
        {
            return Collision.CheckAABBvLineCollision(
                targetHitbox.TopLeft(),
                targetHitbox.Size(),
                handlePos,
                swordPos,
                20f,
                ref point);
        }

        public void SwordPunchCameraModifier(Vector2 hitPos, Vector2 hitDir, float strength, float time = 4f,
            int frames = 6)
        {
            Main.instance.CameraModifiers.Add(new PunchCameraModifier(
                hitPos, hitDir, strength, time, frames));
        }

        public void ScreenRotModify(float rot)
        {
            Main.instance.CameraModifiers.Add(new ScreenRotateModifier
            {
                TargetRotation = MathHelper.ToRadians(rot)  // 其他字段有默认值
            });
        }

        public ModifyScreenPosPlayer mP;


        /// <summary>
        /// 屏幕位置修改
        /// </summary>
        /// <param name="WorldPos"></param>
        public void ScreenPosModify(Vector2 WorldPos)
        {
	        mP.ScreenPosition = WorldPos;
	        mP.modifyScreenPos = true;
        }

        #endregion

        #region 数据存储/读取
        public void SavePos(Vector2 pos,float rot,Vector2 swordend)
        {
            for (int i = index -1; i > 0; i--)
            {
                oldPos[i] = oldPos[i - 1];
                oldRot[i] = oldRot[i - 1];
                oldHandPos[i] = oldHandPos[i - 1];
                oldWorldPos[i] = oldWorldPos[i - 1];
                oldWorldHandPos[i] = oldWorldHandPos[i - 1];
            }
            oldPos[0] = pos-Main.screenPosition;
            oldRot[0] = rot;
            oldHandPos[0] = swordend-Main.screenPosition;
            oldWorldHandPos[0] = swordend;
            oldWorldPos[0] = pos;
        }
		/// <summary>
		/// 记录玩家位置
		/// </summary>
		/// <param name="playerPos"></param>
        public void SavePlayerPos(Vector2 playerPos) {
	        for (int i = index - 1; i > 0; i--) {
		        oldPlayerPos[i] = oldPlayerPos[i - 1];
	        }
	        oldPlayerPos[0] = playerPos;
        }

        /// <summary>
		/// 圆弧取点（等角度间隔，真正对称的圆弧）
		/// </summary>
		/// <param name="start">起点</param>
		/// <param name="end">终点</param>
		/// <param name="arc">弧度（角度制；正数逆时针弯，负数顺时针弯）</param>
		/// <param name="samples">点数</param>
		public static List<Vector2> CircularArcPoints(Vector2 start, Vector2 end, float arc, int samples = 16)
		{
		    List<Vector2> points = new(samples);
		    Vector2 chord = end - start;
		    float chordLen = chord.Length();
		    if (chordLen < 0.001f)
		        return points;

		    float theta = MathHelper.ToRadians(arc);
		    theta = Math.Clamp(theta, -MathF.PI + 0.01f, MathF.PI - 0.01f);

		    // 直线退化
		    if (Math.Abs(theta) < 0.001f)
		    {
		        for (int i = 0; i < samples; i++)
		            points.Add(Vector2.Lerp(start, end, (float)i / (samples - 1)));
		        return points;
		    }

		    float sign = MathF.Sign(theta);
		    float absTheta = Math.Abs(theta);
		    float radius = chordLen / (2f * MathF.Sin(absTheta / 2f));  // 半径恒正
		    if (radius < 0.001f)
		        return points;

		    Vector2 dir = chord / chordLen;
		    Vector2 perp = new Vector2(-dir.Y, dir.X);  // 垂直方向
		    Vector2 bulge = perp * sign;                // 弧凸向
		    Vector2 mid = (start + end) * 0.5f;
		    float centerDist = radius * MathF.Cos(absTheta / 2f);
		    Vector2 center = mid - bulge * centerDist;  // 圆心在凸向反侧

		    float angleStart = MathF.Atan2(start.Y - center.Y, start.X - center.X);
		    float angleEnd   = MathF.Atan2(end.Y - center.Y, end.X - center.X);
		    float angleBulge = MathF.Atan2(bulge.Y, bulge.X);

		    // 有向扫角（先走短路径）
		    float sweep = angleEnd - angleStart;
		    while (sweep > MathF.PI) sweep -= MathF.Tau;
		    while (sweep < -MathF.PI) sweep += MathF.Tau;

		    // 短路径必须经过凸向，否则走长路（保证弯向正确）
		    float midAngle = angleStart + sweep / 2f;
		    float diff = MathF.Atan2(MathF.Sin(midAngle - angleBulge),
		                             MathF.Cos(midAngle - angleBulge));
		    if (Math.Abs(diff) > MathF.PI / 2f)
		        sweep = sweep > 0 ? sweep - MathF.Tau : sweep + MathF.Tau;

		    for (int i = 0; i < samples; i++)
		    {
		        float t = (float)i / (samples - 1);
		        float a = angleStart + sweep * t;
		        points.Add(center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius);
		    }
		    return points;
		}
        /// <summary>
        /// 生成两点间的弯曲弧线点
        /// </summary>
        /// <param name="start">起点</param>
        /// <param name="end">终点</param>
		/// <param name="arc">弯曲弧度（角度制；正数逆时针弯，负数顺时针弯）</param>
        /// <param name="samples">返回的点数</param>
        public static List<Vector2> ArcPoints(Vector2 start, Vector2 end, float arc, int samples = 16)
        {
	        List<Vector2> points = new(samples);

	        // 弦方向
	        Vector2 chord = end - start;
	        float chordLen = chord.Length();
	        if (chordLen < 0.001f)
		        return points;

	        // 由弧度求弧高（弦中点垂直于弦方向的偏移）
	        float arcRad = MathHelper.ToRadians(arc);
	        // 弧半径：r = 弦长 / (2 * sin(弧角/2))，弧高 = r * (1 - cos(弧角/2))
	        float r = chordLen / (2f * MathF.Sin(arcRad / 2f));
	        float sag = r * (1f - MathF.Cos(arcRad / 2f));

	        Vector2 dir = chord / chordLen;
	        Vector2 perp = new Vector2(-dir.Y, dir.X);
	        Vector2 mid = (start + end) * 0.5f;
	        Vector2 control = mid + perp * sag;  // 控制点（弧顶点）

	        // 二次贝塞尔扫过
	        for (int i = 0; i < samples; i++)
	        {
		        float t = (float)i / (samples - 1);
		        float u = 1 - t;
		        points.Add(u * u * start + 2 * u * t * control + t * t * end);
	        }
	        return points;
        }

        public static Vector2 CatMullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;

            return 0.5f * (
                (2 * p1) +
                (-p0 + p2) * t +
                (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 +
                (-p0 + 3 * p1 - 3 * p2 + p3) * t3
            );
        }
        /// <summary>
        /// 获取细分曲线坐标
        /// </summary>
        /// <param name="pos">坐标数组</param>
        /// <param name="catmullPos">返回值</param>
        public void GetCatmullPos(Vector2[] pos, out Vector2[] catmullPos)
        {
            catmullPos = new Vector2[index * CatmullScale];
            int k = 0;
            for (int i = 0; i < pos.Length - 1; i++)
            {

                Vector2 p0 = i > 0 ? pos[i - 1] : pos[i];
                Vector2 p1 = pos[i];
                Vector2 p2 = pos[i + 1];
                Vector2 p3 = i + 2 < pos.Length ? pos[i + 2] : pos[i + 1];
                if(p0==Vector2.Zero|| p1==Vector2.Zero|| p2==Vector2.Zero|| p3==Vector2.Zero)
                    continue;
                catmullPos[k++] = p1;
                for (int j = 1; j < CatmullScale; j++)
                {
                    float t = (float)j / CatmullScale;
                    catmullPos[k++] = CatMullRom(p0, p1, p2, p3, t);
                }
            }
            catmullPos[k] = pos[^1];
        }
        #endregion
    }
}
