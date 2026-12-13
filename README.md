# 霜华笺·霜雪宗 / Frostbloom Scroll 3D

[中文](#中文) · [English](#english)

## 中文

《霜华笺·霜雪宗》是一款第三人称 3D 国风修仙探索游戏。你可以从霜照阙出发，沿千雪长阶走进凝笺主殿，也可以御剑穿过云海，寻找浮空残阁中的机缘。

**技术栈** · Unity 2022.3 LTS、C#、Built-in 渲染管线、uGUI、CharacterController、Particle System、Unity Editor 扩展

### 项目功能

- **角色创建**　选择男修或女修，实时预览角色。六类出生词条共 93 项，支持反复重随，目前只影响角色描述。
- **步行与御剑**　在原地起剑或落剑。步行沿镜头的水平朝向移动，御剑时可随视线爬升、俯冲。冲刺会消耗灵气，并逐渐拉大视野。
- **自由视角与观景**　环绕镜头支持滚轮变焦和遮挡避让。五个预设机位可俯瞰宗门全景、山门、主殿、书楼和月霜台。
- **时辰与参悟**　默认每分钟推进一个时辰，十二时辰为一日。世界事件记入机缘录，在四处地标参悟可提升修为、灵气上限与飞行速度。
- **场景装配**　编辑器工具处理十类建筑与地形模型，按用途配置碰撞，自动拼接台阶、散布浮岛，并生成细雪、灵气光点与云海。

### 本地启动

1. 在 Unity Hub 中添加包含 `Assets`、`Packages` 和 `ProjectSettings` 的项目根目录。建议使用项目记录的编辑器版本 `2022.3.62f3c1`。
2. 等待资源导入完成，打开 [SampleScene](Assets/Scenes/SampleScene.unity)，点击 **Play**。场景已装配好，首次运行无需重新执行编辑器工具。
3. 点击 **新的游戏**，选择角色与出生词条，再点击 **踏入霜雪宗**。

项目使用旧版输入系统。若按键无响应，请在 **Edit → Project Settings → Player → Other Settings → Active Input Handling** 中选择 **Input Manager (Old)** 或 **Both**。

### 操作说明

| 操作 | 按键 |
| --- | --- |
| 步行 / 御剑前进、制动与转向 | WASD |
| 起剑 / 落剑 | V |
| 跳跃 / 飞行时上升 | 空格 |
| 下降 / 冲刺 | 左 Ctrl 或 C / 左 Shift |
| 旋转视角 / 调整距离 | 按住鼠标右键拖动 / 滚轮 |
| 切换鼠标视角模式 / 临时释放光标 | Tab / 按住 Alt |
| 返回角色视角 / 切换观景机位 | 1 / 2–6 |
| 在机缘点附近参悟 | F |

**进度说明**　历法与参悟记录通过 PlayerPrefs 保存在本机。完整角色存档尚未接入，主菜单的读取按钮和 HUD 的保存按钮目前只显示提示。重新建角会沿用同一存档槽的历法与参悟记录。

[运行时脚本](Assets/Scripts) · [编辑器工具](Assets/Editor) · [模型资源](Assets/Models)

## English

Frostbloom Scroll 3D is a third-person exploration game set in the snowbound Shuangxue Sect. Walk from the mountain gate to the main hall along a stairway carved into the peak, or take flight on a sword and seek out the ruins above the clouds.

**Tech stack** · Unity 2022.3 LTS, C#, Built-in Render Pipeline, uGUI, CharacterController, Particle System, Unity Editor extensions

### Features

- **Character creation** — Preview either protagonist and reroll six birth traits drawn from 93 entries. Traits currently provide character flavor only.
- **Movement and sword flight** — Take off and land in place. Walking follows the camera’s horizontal heading, while flight also follows its pitch. Sprinting consumes spirit energy and gradually widens the field of view.
- **Camera and scenic views** — Orbit the character, zoom with the mouse wheel, and let the camera move closer around obstacles. Five viewpoints cover the sect, gate, main hall, library, and Moon Frost Terrace.
- **Time and cultivation** — By default, one real minute advances one of twelve daily periods. The journal records world events. Insights at four landmarks increase cultivation and spirit capacity, with flight speed bonuses at higher ranks.
- **Scene assembly** — Editor tools process ten types of terrain and architecture, assign colliders by role, align stair segments, scatter floating islands, and generate snowfall, drifting lights, and a sea of clouds.

### Local setup

1. In Unity Hub, add the project root containing `Assets`, `Packages`, and `ProjectSettings`. The recorded editor version is `2022.3.62f3c1`.
2. Wait for the initial import, open [SampleScene](Assets/Scenes/SampleScene.unity), and press **Play**. The scene is already assembled. You can skip the editor tools on first launch.
3. Select **新的游戏** (New Game), choose a character and traits, then select **踏入霜雪宗** (Enter the Sect). The character creation menu uses Chinese text.

The game uses the legacy Input Manager. If controls are unresponsive, set **Edit → Project Settings → Player → Other Settings → Active Input Handling** to **Input Manager (Old)** or **Both**.

### Controls

| Action | Input |
| --- | --- |
| Walk / Fly forward, brake, and steer | WASD |
| Take off / Land | V |
| Jump / Ascend in flight | Space |
| Descend / Sprint | Left Ctrl or C / Left Shift |
| Orbit / Zoom | Drag with the right mouse button / Scroll wheel |
| Toggle mouse look / Temporarily release the cursor | Tab / Hold Alt |
| Return to the player camera / Select a scenic view | 1 / 2–6 |
| Gain insight near a landmark | F |

**Progress** · The calendar and collected insights persist locally through PlayerPrefs. Full character saves are still in development. The load and save buttons currently display notices. Creating another character retains calendar and insight data in the same slot.

[Runtime scripts](Assets/Scripts) · [Editor tools](Assets/Editor) · [Models](Assets/Models)
