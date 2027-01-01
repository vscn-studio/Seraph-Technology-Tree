# 领地接入 API

## 服务端配置

服务器首次载入世界时生成 `ModConfig/vssttmod.json`。修改后重启服务器生效。

`Providers` 数组顺序就是查询优先级。默认先查 `vsscsmod` 部落，再查原版领地。示例中的第三方服务默认关闭，填写实际服务键并启用后生效。每个 `Id` 必须唯一且不含冒号，`vsscsmod` 与 `vanilla` 为内置保留值。

`BlocksPerPlayerPerTick` 为每位在线玩家每 400 毫秒补查的方块数，运行时限制在 0 至 512 之间。设为 0 关闭走近补记，实际放置、交互、破坏和击杀事件继续记录。

## 无 DLL 依赖的委托协议

领地模组在服务端 `StartServerSide` 向 `api.ObjectCache` 注册下列类型的委托。完整示例见 [examples/TerritoryProvider.cs](examples/TerritoryProvider.cs)。

```csharp
System.Func<IServerPlayer, BlockPos,
    (string Id, string Name, bool Allowed)?>
```

`CacheKey` 必须与配置完全一致。使用完整的 `System.Func` 类型名可以避免与游戏 API 中的同名类型冲突。

| 返回值 | 科技树处理 |
| --- | --- |
| `null` | 此位置没有该服务的领地，继续查询下一服务 |
| `(id, name, true)` | 将本次记录归入该领地 |
| `(id, name, false)` | 此位置存在领地但玩家无建造权，立即停止查询 |
| 抛出异常、委托缺失或空 ID | 暂停该次记录，停止回退并记录一次服务错误 |

`Id` 应是永久标识，不能使用可修改的显示名称。最终存档键自动添加配置中的服务 ID 前缀。跨维度使用相同 ID 会共享进度，需要分开记录时由提供方把维度纳入 ID。

`Name` 是展示名称，可随领地改名。查询必须使用传入的实际动作坐标和 `position.dimension`，并实时检查建造权限。不要仅凭玩家所属部落推断动作位置的归属。

委托在服务器主线程执行，应保持快速、无副作用，避免网络访问或强制加载区块。启用但未注册的服务会阻止低优先级回退，因此请在服务器进入世界前完成注册。卸载时仅删除自己注册的委托。

## 内置适配器

### 炽天使文明模拟

适配整合包中的 `vsscsmod 1.0.13`，通过其领地索引方法 `TerritoryAt(BlockPos)` 和权限方法 `CanBuildFor(TribeRecord, string)` 查询实际地块，沿用成员、建造授权及授权有效期规则。使用 `TribeRecord.Id` 保存，部落改名和迁移不改变该 ID 时保留进度。

当前版本没有公开的领地查询服务，科技树采用缓存的反射方法绑定，未修改文明模拟项目。上游修改这些方法签名时，适配器会报错并暂停记录，防止误记到重叠领地。

### 原版领地

沿用原版玩家所有权、玩家组所有权、玩家建造授权及组建造授权。仅使用、仅通行、对所有人开放使用和创造模式管理特权都不会单独赋予科技记录权限。

原版领地没有永久 ID。本模组将实时领地对象映射到随机 ID，随世界保存所有者与完整几何边界，用于下次启动时精确恢复。在线同一领地对象的扩建、缩减和改名保留记录，所有者变更或已检测到的撤销重建使用新 ID。同一所有者的多块领地独立记录。

如果在科技树运行间隙直接编辑存档，或在两次查询之间删除并重建完全相同的领地，游戏缺少足够信息保证区分。第三方工具若替换原版领地对象，也可能被识别为新领地。需要永久 GUID 语义的服务器可优先配置提供该能力的领地服务。

## 数据与判定

- 记录归属取实际事件坐标，击杀取受害实体死亡位置。
- 高优先级命中后只归属一处领地，无权和服务异常均停止回退。
- 玩家当前位置的领地名称、权限和进度每 400 毫秒重新查询并同步。
- 同一领地的有建造权成员共享科技记录，跨领地、跨服务隔离。
- 野外与访客只浏览卡片，不保存个人替代进度。
- 进度是永久科技记录，拆除设施不会撤回已经取得的科技记录。
- 走近补记只扫描玩家附近 11×11×7 范围中的已加载区块，逐方块检查实际所属领地。
- `use` 代表交互开始，不等同于生产完成。卡片说明会明确区分。
- 父子连线提供科技阶段引导，不阻止提前建设。组合阶段需要同一领地具备全部子条件记录。

世界存档键为 `vssttmod:territories-v1` 和 `vssttmod:native-claims-v1`。数据在游戏的 `GameWorldSave` 事件和模组释放前写入世界存档。游戏在最终世界保存之前释放模组，因此释放前的写入是必要的。不写入玩家背包或玩家存档字段。

## 添加科技卡片

服务器从 `ModConfig/vssttmod/questbook.json` 读取单个 UTF-8 JSON 包。参考[制作教程与示例](assets/vssttmod/config/starter.json)及[完整整合包](books/seraph/questbook.json)。根对象需要 `Format: 1`、阶段数组 `Chapters`、教程对象 `Guide`，可选关联表 `Coverage`、介绍页图标所用卡片 ID `IntroductionIcon` 和视频搜索开关 `VideoSearch`。客户端只读取服务器快照。指令清单使用独立请求。

- `TreeSnapshot` 在首次同步和发布后附带 GZip 压缩的 `Book`，其他快照只带版本、编辑权限和进度。文件上限 4 MiB，传输上限 900,000 字节。最多 256 个阶段，每阶段 1 至 256 张卡片，依赖深度最多 128。
- `BookSave` 携带草稿基于的 `BaseVersion` 和完整压缩包。服务器复核 `controlserver`、版本、文件是否被外部修改、格式和依赖，建立新的判定索引，原子替换文件并保留上一版 `.bak`。失败返回 `BookError`。损坏的文件不会被默认包覆盖。手工替换后需重启。
- 领地进度仍以任务 ID 为键。给无关的新任务分配新 ID，以免继承旧记录。删除任务后，其子任务接到最近保留的上级。若其他组合任务还依赖它，先修改组合条件。

阶段对象的可选字段 `Sound` 指定原版音效在 `sounds/` 下的相对路径，省略 `.ogg` 后缀，例如 `effect/anvilhit1`。`SoundVolume` 为 0 到 1 之间的音量系数，默认为 1。切换分类只播放目标分类的音效。省略 `Sound`、将音量设为 0 或再次点击当前分类时保持安静。以下字段属于阶段的 `Cards` 数组中的单张卡片。

| 字段 | 用途 |
| --- | --- |
| `Id` | 全局唯一小写字母、数字或下划线标识 |
| `Parent` | 引导父节点 ID，根节点为空字符串 |
| `Title`、`Goal`、`Tip` | 技术名称、建设目标与掌握条件 |
| `Flavor` | 可选趣味短句，仅用于详情，不参与技术判定 |
| `Event` | `read`（纯阅读，`Codes` 为空数组）、`structure`、`place`、`use`、`break`、`kill`、`map`、`sketch` 或 `all` |
| `Codes` | 事件目标的完整资源代码或星号通配模式，`all` 时为全部所需卡片 ID |
| `GroundStorage` | 可选，默认为 `false`。对 `structure` 卡片启用后，原版 `game:groundstorage` 中实际摆出的匹配方块也可计入，例如木制淘洗盘。普通箱柜和玩家背包不计入 |
| `Icon`、`Recipes`、`Plan` | 可选的完整图标代码、配方产物模式数组和分步结构演示 |
| `Mods` | 信息性模组关联，安装后不会自动推进科技 |

一般事件的多个代码为任选其一，`all` 的多个卡片为全部满足。普通方块事件仅匹配方块注册表，`kill` 仅匹配实体注册表，map 和 sketch 只匹配 Immersive Maps 物品注册表。每次领地同步时，服务端只在有建造权的范围内读取主手。map 要求普通纸图有完整位置和有效旋转角，sketch 另要求有已保存的手绘数据。两者都不验证领地申请或审批结果。图标由客户端在玩家已安装的物品和方块中查找，不参与领地判定。目标不存在时显示为不可用，依赖不可用目标的组合卡也不可用。

例子中的 `structure` 同时接受成功放置和附近已有设施观察，`place` 只接受实际放置。新条件不要把背包持有写成设施建设或生产完成。

## 语言文件

简体中文和英文分别放在 [zh-cn.json](assets/vssttmod/lang/zh-cn.json) 和 [en.json](assets/vssttmod/lang/en.json)。文件中的键省略 `vssttmod:` 前缀。

- 阶段的 Name、Theme 以及任务的 Title、Goal、Tip、Flavor 直接来自任务包。对应字段加 En 后缀可提供英文，省略或留空则使用默认文本。重排卡片不会改变阶段名称。
- Guide.Introduction 和 Guide.Lessons 的 Zh、En 是默认文本和英文。英文留空时回退到默认文本。编辑单张卡片的共享教程时只分离被修改的一张。
- `Format: 1` 可在根对象加 `"Languages": ["ja", "pt-br"]`，也会自动收集各处 `Translations` 的键。默认文本 `zh-cn` 和英文 `en` 仍用原字段。其他语言编码用小写，首段为 2 至 8 个字母，后续各段为 1 至 8 个字母或数字，用短横线相连，总长不超过 32 个字符。界面输入会自动将下划线换成短横线并转小写。
- 在需要翻译的对象上加 `Translations`。阶段支持 `Name`、`Theme`，任务支持 `Title`、`Goal`、`Tip`、`Flavor`，介绍与教程支持 `Text`、`Prepare`、`Result`。例如任务可写 `"Translations": {"ja": {"Title": "たき火"}}`。结构步骤和模组说明的单句译文可在 JSON 中写成 `"Translations": {"ja": "説明"}`。
- 按字段读取非空翻译。以 `pt-br` 为例，先查 `pt-br`，再查 `pt`、英文和默认文本。中文变体缺译时使用默认文本。客户端和服务端均需使用支持这些字段的版本，旧版保存时会丢弃它不认识的字段。
- 聊天模板 `chat` 的 `{0}` 代表科技链接列表。保留颜色标签内文字末尾的半角空格和 `chat-separator` 两侧的半角空格，原版富文本会按字体宽度为这些空格留出间距。
- 领地提示按收件玩家的语言显示，玩家起的名称和第三方服务提供的名称原样保留。

## 客户端科技链接

客户端注册 `vssttmod://<Id>`，可在支持原版 VTML 的富文本中使用 `<a href="vssttmod://knap">石器打制</a>`。点击后会打开窗口并定位到该科技。链接使用卡片 ID，显示文字可独立翻译。未知 ID 会被忽略，跳转不会修改领地进度。

## 开发与验证

### 科技目录

`scripts/make-catalog.py` 维护科技定义和模组关联。先把 `VS_PACK` 设为整合包模组 ZIP 所在目录，运行 `python -X utf8 scripts/make-catalog.py --check`，可直接比对当前整合包与独立任务包。去掉 `--check` 会更新 `books/seraph/questbook.json` 的 Chapters 和 Coverage，保留翻译、图标、配方、结构与教程。脚本排除科技树自身和独立的成就模组。

常规测试使用 [tests/fixtures/registry.txt](tests/fixtures/registry.txt) 中的 655 个 1.22.8 整合包代码样本。石地砖取自客户端加载日志，六种木工设备取自「木工自动化联调线」蓝图的方块表。无前缀的行代表方块，感叹号开头的行代表实体，@ 开头的行代表地图物品。新增条件时，应从实际加载后的注册表中补充对应样本。生成脚本会逐条检查目标模式是否有样本。样本覆盖检查不能证明其他整合包也加载了这些内容。

### 任务书与物品渲染

- 任务包中的 `Guide` 随服务器配置同步。Introduction 只包含单页介绍的 Zh 和 En 文本。Lessons 中多个同类任务可共享一组说明，每行一步。每个普通任务只绑定一组。组合任务通过 Codes 自动生成可点击条件。Handbook 可填已安装的 seraphguidepackage 章节 ID。PrepareZh / PrepareEn 为准备材料，ResultZh / ResultEn 为实际产物或用途，不触发发奖。
- MainPath 是可选的卡片 ID 数组，同一 ID 只出现一次，组合项放在子任务之后。「继续引导」使用当前领地的可用和掌握状态，目录和科技树仍可自由选择。
- Videos 是可选字典，键为任务 ID 或介绍页的 intro，值为 BV 开头、后跟 10 位英数字的视频号。开启 VideoSearch 后，未配置视频的任务提供关键词搜索。链接通过原版确认后在浏览器打开。客户端不加载网页播放器。
- Lessons 可选 Materials 数组，填写 1 至 6 个完整物品或方块代码。任务页在正文上方显示可点击的示例，未安装的物品自动跳过。[QuestRecipes](src/QuestRecipes.cs) 按产物匹配任务 Codes，另为起火器、编篮等任务指定对应配方。只读取已启用、允许手册展示且原版三行三列控件能显示的配方。各世界分别建立索引。使用游戏随附的 VSSurvivalMod.dll 中的手册页码规则区分产物。单个产物的配方传给同一个 SlideshowGridRecipeTextComponent，多种产物按页码去重后列出图标，点击通过 handbook 协议打开详情。
- [CommandIndex](src/CommandIndex.cs) 递归读取两端 IChatCommandApi。打开清单时客户端在 vssttmod 通道发送 CommandRequest，服务器按玩家返回含角色和指令元数据的 CommandSnapshot，同一连接 1.5 秒内只响应一次。原版权限根据默认角色归类，扩展权限单列，实际可用性取自 IsAvailableTo。文明模拟手动解析的子命令另行补录。其他未公开注册的子命令无法自动枚举。
- [QuestCommands](src/QuestCommands.cs) 只允许 CommandIndex.Queries 内的固定只读指令直接运行。其他可用项调用原版 chattype 协议预填。命令沿用游戏聊天和服务端权限检查。清单在裁剪区内复用原版按钮与动态文本，按滚动位置更新可见行。[指令中文说明](assets/vssttmod/config/commands-zh-cn.json) 以完整指令路径为键，权限和角色分别使用 privilege. 和 role. 前缀。客户端按本地语言显示，保留实际指令、参数和未收录的原始说明。
- [pack-notes.txt](scripts/pack-notes.txt) 每行依次为以空格分隔的模组 ID、中文提示、英文提示，三段用竖线分隔。更新后运行 make-catalog.py 更新任务包中的 Coverage。详情按关联模组显示提示，相同内容只显示一次。依赖和兼容说明不改变判定。
- [QuestItems](src/QuestItems.cs) 优先选择代表物或匹配的手册栈，再查方块注册表。组合任务取可显示的条件物。客户端按世界缓存临时槽位，用 RenderItemstackToGui 在滚动裁剪区内绘制。缺失时保留文字。
- [QuestBlueprint](src/QuestBlueprint.cs) 读取卡片 Plan.Stages 的方块代码与相对坐标。[QuestPreview](src/QuestPreview.cs) 通过 TesselateBlock 和 UploadMultiTextureMesh 渲染本地模型，配件可另指定 Shape，按实际顶点范围缩放。缺失模型时退回任务物品。只有 Particles 标记的方块会读取自身的 ParticleProperties，粒子限于预览区。切换步骤和关闭时释放网格。Elements 筛选模型节点，Spin 和 PivotY 指定旋转轴与轴心高度。动画只在预览中更新矩阵，不接入世界动力网络。
- 左目录、分支树和任务各有独立 GuiDialog。任务窗打开时，主树暂停绘制与输入并保留画布位置。目录用 GuiElementConfigList，树节点用 GuiElementMainMenuCell，任务正文用 GuiElementRichtext。
- [编辑浮窗](src/QuestEditorWindow.cs)保留底层目录、分支树和表单，只允许最上层接收输入。表单用原版分页、下拉菜单、整数输入框和开关。添加语言或选择代码时再打开一层窗口，取消后沿用原表单。
- 构建脚本从 `assets/vssttmod/` 下的 `config` 和 `lang` 目录收集 JSON，将[素材声明](ASSET-CREDITS.md)写入模组 ZIP 的 `THIRD-PARTY-NOTICES/ASSET-CREDITS.txt`。
- 离屏测试拦截物品绘制并以测试网格验证上传、旋转、粒子触发和释放，预览图中的物品与结构区域留空。实际模型、游戏输入与多人同步需在客户端检查。

### 测试项目

`./build.ps1 -RunTests` 编译解决方案并执行 `tests/Tests.csproj`。其他项目按需运行。原版游戏安装路径通过环境变量 `VS_GAME` 指定。

| 项目 | 用途 |
| --- | --- |
| [Preview](tests/Preview) | Windows 下离屏检查卡片、滚动条、聊天链接、三档缩放、配方与材料点击、指令权限及音效。输出到 `artifacts`，使用原版窗口控件，聊天背景为模拟显示 |
| [TribeIntegration](tests/TribeIntegration) | 在装有科技树、独立任务书、文明模拟和匹配整合包的隔离服中验证部落权限、身份、可判定任务、教程材料、配方覆盖与指令注册情况。纯阅读卡不计入可判定任务 |
| [SaveLifecycle](tests/SaveLifecycle) | 在只装科技树和该测试模组的隔离服中，连续启动同一测试世界两次，验证科技记录恢复 |

两个服务端测试模组仅用于独立的临时数据目录。将对应项目输出的 DLL 和同目录的 `modinfo.json` 放入测试服 `Mods` 下单独的子目录。结果写入服务端数据目录下的 `vssttmod-tests`。SaveLifecycle 会写入测试标记并自动关闭服务器，切勿装入正式世界。

离屏检查无法涵盖完整的客户端输入和多人同步。整合包隔离测试曾出现区块清理线程异常和停服超时，尚未确认长期运行稳定性。
