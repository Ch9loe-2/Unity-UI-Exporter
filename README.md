# Unity-UI-Exporter
把当前场景里所有 UI 的层级、位置、尺寸、锚点导出成一份 JSON，直接喂给大模型，而不是让 AI 去猜截图上的像素。

## 为什么做这个
多模态大模型「看」UI 截图时，读不准层级关系、锚点类型和相对距离，也答不上来「分辨率一变这块会不会崩」。与其让它猜，不如把底层数据交出去：

- 让 AI 检查布局问题：对不齐、该用拉伸锚点却用了点锚点、pivot 偏了导致缩放走形。
- 让 AI 根据 JSON 写自动排版逻辑，或者补全「按数据还原界面」的代码。

## 快速开始
1. Clone 本仓库。
2. 用 Unity Hub 打开（2022.3.x，本工程 `ProjectVersion.txt` 写的是 2022.3.62f3c1）。
3. 菜单栏 `Tools → UI Exporter → Export Layout`。
4. 工程根目录（与 `Assets` 同级）生成 `UILayout.json`。

想装进已有的工程：把 `Assets/Unity-UI-Exporter` 整个文件夹拖进你工程的 `Assets` 下即可，不需要装任何第三方包。

## 输出示例
```json
{
  "sceneName": "Main",
  "unityVersion": "2022.3.62f3c1",
  "exportedAt": "2026-11-27 19:40:12",
  "canvasCount": 1,
  "nodeCount": 3,
  "nodes": [
    {
      "name": "Canvas",
      "type": "Canvas",
      "anchoredPosition": { "x": 0.0, "y": 0.0 },
      "sizeDelta": { "x": 0.0, "y": 0.0 },
      "anchorMin": { "x": 0.0, "y": 0.0 },
      "anchorMax": { "x": 0.0, "y": 0.0 },
      "pivot": { "x": 0.0, "y": 0.0 },
      "path": "Canvas"
    },
    {
      "name": "Background",
      "type": "Image",
      "anchoredPosition": { "x": 0.0, "y": 0.0 },
      "sizeDelta": { "x": 0.0, "y": 0.0 },
      "anchorMin": { "x": 0.0, "y": 0.0 },
      "anchorMax": { "x": 1.0, "y": 1.0 },
      "pivot": { "x": 0.5, "y": 0.5 },
      "path": "Canvas/Background"
    },
    {
      "name": "Title",
      "type": "Text",
      "anchoredPosition": { "x": 0.0, "y": 120.0 },
      "sizeDelta": { "x": 400.0, "y": 60.0 },
      "anchorMin": { "x": 0.5, "y": 0.5 },
      "anchorMax": { "x": 0.5, "y": 0.5 },
      "pivot": { "x": 0.5, "y": 0.5 },
      "path": "Canvas/Title"
    }
  ]
}
```

上面 `Background` 就是全屏背景：`anchorMin(0,0)`、`anchorMax(1,1)` 表示锚框拉满父物体，这时 `anchoredPosition` 和 `sizeDelta` 都是 `0`，意思是「完全贴合父物体」，单看这两个数读不出任何位置信息。

## 字段说明
| 字段 | 含义 |
| --- | --- |
| `name` | 物体名称 |
| `type` | 组件类型，见下节 |
| `path` | Hierarchy 路径，用来区分一堆同名的 `Image` / `Text` |
| `anchoredPosition` | 相对锚点的偏移；拉伸锚点下是「与锚框的偏差」，不是屏幕坐标 |
| `sizeDelta` | 尺寸；拉伸锚点下是「相对锚框的差值」，为 0 表示跟随父物体 |
| `anchorMin` / `anchorMax` | 锚框的两个角，归一化坐标（父物体左下 `(0,0)`，右上 `(1,1)`）。`min == max` 是点锚点，不等是拉伸锚点 |
| `pivot` | 轴心点，决定 `anchoredPosition` 的基准，也影响缩放和旋转 |

整份文档另外带 `sceneName`、`unityVersion`、`exportedAt` 和 `canvasCount` / `nodeCount` 两个计数。

## 类型是怎么判断的
按还原界面时的信息量从高到低依次判断，命中就停：

`Text`（含 TextMeshPro）→ `Image` → `RawImage` → `Button` → `Toggle` → `Slider` → `ScrollRect` → `InputField` → `Dropdown` → `Canvas` → `RectTransform`

- 文本优先于图片：一个物体同时挂 `Text` 和 `Image` 时按 `Text` 记。
- TextMeshPro 用类型名匹配（`TextMeshProUGUI` / `TextMeshPro`），所以工程里没装 TMP 也能编译，不会因为缺命名空间报错。
- 什么都没挂的纯布局容器记成 `RectTransform`。

## 遍历规则
- `FindObjectsOfType<Canvas>(true)`，未激活的物体也包含在内。
- 只从「顶层 Canvas」往下走：祖先里还有 Canvas 的子 Canvas 会跟着父级一起被遍历到，不会重复导出。
- 场景里一个 Canvas 都没有时不会静默失败，会弹对话框说明原因，同时在 Console 留一条 Warning。

## 配合大模型
把 `UILayout.json` 发给你的 AI，可以这样问：

> 这是我 Unity 项目里的 UI 布局数据（JSON）。请分析这些元素的层级和锚点设置，重点指出哪些元素在分辨率变化时会变形或错位，并给出具体的修改方案。

也可以让它反过来做事：

> 按这份 JSON 帮我还原对应的 UGUI 层级和 RectTransform 参数，扩展分辨率下要保持现在的位置关系。

## 工程结构
```
Assets/Unity-UI-Exporter/Editor/UIExporter.cs   # 菜单、遍历、序列化，全在这一个文件
Packages/manifest.json                          # 只依赖内置 ugui
ProjectSettings/ProjectVersion.txt              # 2022.3.62f3c1
```
`Editor` 这个文件夹名是 Unity 的硬规则：里面的脚本只编进编辑器程序集，不会打进游戏包。

## 已知限制
- **只导结构数据，不导外观**：没有 sprite 名、颜色、字体、文字内容。要更高还原度，这些得后续版本补。
- **`anchoredPosition` / `sizeDelta` 不能单独用**：必须配合 `anchorMin` / `anchorMax` / `pivot`，否则拉伸锚点下的布局读不出来。
- **层级是路径字符串**：没有父子 id，也没做树形嵌套。节点很多时建议自己按 `path` 的 `/` 切分重组。
- **只导当前打开的场景**：没实例化的 Prefab 资产不在结果里；多场景叠加的情况需要自己逐个打开导出。
- `UILayout.json` 写在工程根目录、不在 `Assets` 下，所以不会触发资源导入，也不会自动进版本库——要留对照样本就手动提交，否则建议加进 `.gitignore`。
- 目前没有单元测试，验证方式是打开工程点一次菜单。

## 许可
MIT，见 [LICENSE](LICENSE)。商用、闭源项目里直接用都行，保留版权声明即可。
