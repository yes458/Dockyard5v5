# 素材与许可清单（阶段5打包）

审计日期：2026-12-17（云端工程 `~/workspace/fps-training-stage4` 实查）。
配套工具：`Assets/_Project/Editor/AssetAudit.cs`，规则与本文件一一对应；
Release 构建在未记录项 >0 时拒绝出包。**查不清来源的一律列「未记录」，
不编授权。** 云端是源码为主的检出：代码生成的贴图/材质/网格在云端
多只有 `.meta`（421 个孤儿 meta，见下），本体在笔记本 Setup 时生成；
所以本清单按「生成器 + 精确文件名/目录」记录，真机必须重跑 AssetAudit
以笔记本上的真实文件为准。

## 结论（云端快照）

- Assets 下非 meta 文件 455 个（198 cs、127 asset、97 mat、13 fbx、
  9 asmdef、4 unity、2 json、2 png、2 shader、1 xml；阶段5并行编码中，
  cs 数还会涨，审计工具按规则判不按数判）。
- **零外部贴图、零外部模型、零音频文件、零字体文件、零 DLL、零
  prefab/anim/controller。** 二进制素材只有 13 个 FBX 和 PNG（审计时
  2 张小地图，其后加 8 张原创应用图标），来源全部可查（下）。
- 未记录：**0 项素材**。两个如实标注的缺口不是素材授权问题：
  (1) 应用图标——原创图标已云端生成（下「贴图」节，8 个尺寸），但
  `PlayerSettings.SetIcons` 接线待真机（见
  `Tools/stage5-icon-wiring-2026-12-17.md`），接线前笔记本上大概率
  仍是 Unity 默认图标，未真机确认；(2) `ProjectSettings` 云端只有
  ProjectVersion.txt，公司/产品/版本以 `Stage4Build.ApplyPlayerSettings`
  代码为准（FpsTraining / FPS Training Stage 3），笔记本实际
  ProjectSettings 未核。

## Unity 引擎与包

Unity 2022.3.62f3（笔记本实装；云端 ProjectVersion.txt 仍写
2022.3.0f1，是旧检出残留）。引擎使用受 Unity 许可证条款约束
（Personal 许可证真机已确认可用；分发/收入门槛以 Unity 当期条款为准，
本清单不代替法务判断）。包版本以 `Packages/manifest.json` +
`packages-lock.json` 实查为准；Unity 官方包普遍为 Unity Companion
License（限 Unity 依赖项目使用；URP、Animation Rigging、Input System
的官方 LICENSE 页 2026-12-17 已核为该许可，其余包未逐个打开 LICENSE
页，标注为「Unity 官方包，许可见包内 LICENSE」不逐个断言）。

| 包 | 版本 | 用途/备注 |
|---|---|---|
| com.unity.render-pipelines.universal | 14.0.12 | URP；Unity Companion License（已核） |
| com.unity.render-pipelines.core | 14.0.12 | URP 依赖 |
| com.unity.render-pipelines.universal-config | 14.0.10 | URP 依赖 |
| com.unity.inputsystem | 1.14.0 | 输入；Unity Companion License（已核） |
| com.unity.ugui | 1.0.0 | uGUI（内置） |
| com.unity.animation.rigging | 1.2.1 | 手臂 IK；Unity Companion License（已核） |
| com.unity.burst / mathematics | 1.8.21 / 1.2.6 | Rigging 传递依赖 |
| com.unity.shadergraph / searcher | 14.0.12 / 4.9.2 | URP 传递依赖；工程无 ShaderGraph 素材 |
| com.unity.test-framework / ext.nunit | 1.1.33 / 1.0.6 | 仅测试，不进 Player 玩法代码 |
| com.unity.modules.* | 1.0.0 | 引擎内置模块 |

无 TextMeshPro、无 Localization 包、无任何 Asset Store / 第三方包。

## 原创代码与数据

- `Assets/_Project/**/*.cs`、9 个 `.asmdef`：本项目原创代码。
- `Resources/Localization/zh-CN.json`、`en.json`：原创文案与原创
  显示名（内部 ID 保留，玩家可见名走本地化表）。
- `Resources/Shaders/DockyardText.shader`、
  `ViewmodelVertexColor.shader`：原创着色器（include URP ShaderLibrary，
  属上表 URP 包）。
- `Assets/link.xml`：项目配置（定向 IL2CPP 保留）。
- `Resources/Stage5/AboutLicenses.txt`：游戏内关于页文本（本清单摘要）。

## 模型（13 FBX，全部原创脚本生成）

`Models/Viewmodels/` 六 viewmodel + GloveArms，
`Resources/ViewmodelTP/` 六第三人称低模。生成脚本
`Tools/blender/build_viewmodels_bpy.py` + `viewmodel_model_data.py`，
Blender 4.0.2（Ubuntu apt 隔离解包）导出，`verify_fbx_bpy.py` 独立
重导入校验 problems 空（README 2026-12-16 深夜节）。Blender 是 GPL
工具，但其输出作品不因此成为 GPL；模型几何全部来自本项目脚本数据，
未导入任何第三方模型。第一人称当前运行时以程序化模型为主（2026-12-16
返工），FBX 仍在工程内、第三人称在用，照实记录不删。

## 贴图（全部程序化，精确文件名审计）

- `Textures/` 58 张：`Editor/SceneTextures.cs` 种子噪声生成
  （albedo/normal/gloss + Clouds），云端只有 meta，Setup 时确定性重写。
- `Materials/WeaponViewmodels/Textures/` 15 张：
  `Editor/WeaponModelKit.cs` 程序化 PBR。
- `Maps/DockyardMinimap.png`、`Resources/Dockyard/DockyardMinimapBase.png`：
  `DockyardSceneBuilder` 对原创地图的俯视渲染（1140×1940）。
- `Resources/Stage5/AppIcon-{1024,512,256,128,64,48,32,16}.png`：
  原创应用图标（深青码头、集装箱堆、岸桥吊箱），
  `Tools/generate_app_icon.py` 用 PIL 纯矩形/线条程序化绘制，无源图、
  无字体、无第三方元素或配色；2026-12-17 云端生成并亲看 256 版。
  SetIcons 接线待真机，见 `Tools/stage5-icon-wiring-2026-12-17.md`。
- 地图/场景运行时贴图（DockyardArtTextures 等）在内存生成，不落文件。
- AssetAudit 按精确文件名匹配：外部图片丢进生成目录仍会报未记录。

## 代码生成的 Unity YAML

- 场景 5 个（Range / Dockyard_Main / Dockyard_Test / Movement_Range /
  Wallbang_Range）：Stage4Build/WallbangRangeSceneBuilder 生成。
- `Resources/PenetrationConfig.asset` 与 `Resources/SurfaceProfiles/`
  6 个材质档（Concrete/Container/Glass/Ground/Metal/Wood）：b22 穿墙
  系统本项目数值（厚度上限/保留率），代码创建，无第三方素材。
- `Config/` 21 个 ScriptableObject（武器/比赛/经济/爆能器/Bot 等）：
  catalog 代码创建、数值本项目调参。
- `Materials/`、`Meshes/WeaponViewmodels/`（236 个网格 meta）、
  `Models/Viewmodels/Generated/`（48）、`Maps/Generated/`（190 文件）、
  `Movement/Generated/`、`Settings/`（URP asset/renderer）、
  `Resources/Tactical/`（战术目录/地图分析，笔记本生成）：全部
  builder/catalog 代码产物，审计只接受 .asset/.mat。
- `Assets/UniversalRenderPipelineGlobalSettings.asset`：Unity/URP 生成。
- `Assets/InitTestScene*.unity`：Test Framework 临时场景，审计报警告，
  不得进构建场景列表。

## 音频（零音频文件）

全部运行时合成：`EffectsPool.cs`（枪声/刀/击杀 KillSynth、KnifeSynth
等 `AudioClip.Create`）、`SpikeArt.cs`（爆能器）。无采样、无第三方
音效库、无录制素材。阶段5音频整合若新增合成器仍属本条；若引入任何
音频文件，必须先补本清单再过审计。

## 字体（不分发）

`UiFont.cs` 用 `Font.CreateDynamicFontFromOSFont` 读操作系统字体
（微软雅黑/黑体/Arial 回退链），包内无字体文件、不再分发字体。
代价如实说：无中文字体的 Windows 上中文可能缺字；打包 README 已写
系统需求。未取得/未打包 OFL 字体，不声称已解决。

## 名称与第三方权利

玩家可见标题、武器/地图/模式显示名均为原创（本地化表）；
内部 ID/资产文件名保留开发期代号，不进玩家可见文案（DisplayNames
桥接 + 测试断言，整合方负责）。不含 Riot 或其他游戏的模型、贴图、
图标、文字、标志、原声；参考视频/截图在工程外，不进包。

## 维护规则

新增素材/包：先在本文件记来源与许可，再同步 AssetAudit 规则；
两者不一致时以审计报告的 UNRECORDED 为准停下来查，不许改规则
蒙混过关。
