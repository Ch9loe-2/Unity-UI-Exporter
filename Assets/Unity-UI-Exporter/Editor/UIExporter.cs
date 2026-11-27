// ---------------------------------------------------------------------------------------------
//  UIExporter.cs  ·  Unity-UI-Exporter  ·  Unity 2022.x
//
//  作用：
//    把当前打开场景里所有带 RectTransform 的 UI 物体，导出成一份格式化的 UILayout.json，
//    可用于界面还原、布局比对、文档归档。
//
//  导出字段：
//    name / type / anchoredPosition / sizeDelta / anchorMin / anchorMax / pivot / path
//    锚点三件套（anchorMin、anchorMax、pivot）用于还原 stretch 锚点下"位置与尺寸"的真实含义。
//
//  用法：
//    顶部菜单栏 → Tools → UI Exporter → Export Layout
//    导出文件位于工程根目录（与 Assets 同级）的 UILayout.json
//
//  注意：
//    本脚本放在 Editor 文件夹下，Unity 会自动把它编进 Editor 程序集，
//    只在编辑器里存在，不会被打进最终的游戏包。
// ---------------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace UnityUIExporter.EditorTools
{
    /// <summary>菜单入口 + 导出主流程。</summary>
    public static class UILayoutExporter
    {
        // 菜单路径（需求固定为 Tools/UI Exporter/Export Layout）
        private const string MenuPath = "Tools/UI Exporter/Export Layout";

        // 输出文件名，写到工程根目录
        private const string OutputFileName = "UILayout.json";

        // -----------------------------------------------------------------------------------------
        //  菜单入口
        // -----------------------------------------------------------------------------------------
        [MenuItem(MenuPath, false, 10)]
        private static void ExportLayoutFromMenu()
        {
            try
            {
                ExportLayout();
            }
            catch (Exception exception)
            {
                // 任何未预料的异常（磁盘写入、序列化……）都在这里兜底，避免把红字堆到 Console 就撒手不管
                Debug.LogError("[UI Exporter] 导出失败：\n" + exception);
                EditorUtility.DisplayDialog(
                    "UI Exporter",
                    "导出失败：" + exception.Message + "\n\n详细信息请查看 Console 面板。",
                    "确定");
            }
        }

        // -----------------------------------------------------------------------------------------
        //  导出主流程（返回 true = 成功；false = 未导出，对话框已提示原因）
        // -----------------------------------------------------------------------------------------
        public static bool ExportLayout()
        {
            Scene activeScene = SceneManager.GetActiveScene();

            // ① 场景里必须有 Canvas，否则没有任何 UI 可导（需求中的"找不到 Canvas"异常分支）
            //    FindObjectsOfType 传 true，表示连"未激活"的物体也一起找出来
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            if (allCanvases == null || allCanvases.Length == 0)
            {
                const string noCanvasMessage =
                    "当前场景中找不到任何 Canvas，无法导出 UI 布局。\n请先创建 Canvas（GameObject > UI > Canvas）后再试一次。";
                Debug.LogWarning("[UI Exporter] " + noCanvasMessage);
                EditorUtility.DisplayDialog("UI Exporter", noCanvasMessage, "知道了");
                return false;
            }

            // ② 嵌套 Canvas（子 Canvas）会作为父 Canvas 的子物体被一起遍历到，
            //    所以这里只保留"顶层 Canvas"，避免同一个物体被重复导出
            List<Canvas> rootCanvases = new List<Canvas>();
            foreach (Canvas canvas in allCanvases)
            {
                if (IsRootCanvas(canvas))
                {
                    rootCanvases.Add(canvas);
                }
            }

            // ③ 准备导出文档
            UILayoutDocument document = new UILayoutDocument
            {
                sceneName = activeScene.name,
                unityVersion = Application.unityVersion,
                exportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                canvasCount = rootCanvases.Count,
                nodes = new List<UILayoutNode>()
            };

            // ④ 逐个顶层 Canvas 深度优先遍历
            foreach (Canvas canvas in rootCanvases)
            {
                CollectNodesRecursively(canvas.transform, string.Empty, document.nodes);
            }

            document.nodeCount = document.nodes.Count;

            if (document.nodeCount == 0)
            {
                const string emptyMessage =
                    "Canvas 存在，但其中没有任何带 RectTransform 的物体，没有可导出的内容。";
                Debug.LogWarning("[UI Exporter] " + emptyMessage);
                EditorUtility.DisplayDialog("UI Exporter", emptyMessage, "知道了");
                return false;
            }

            // ⑤ 序列化为"格式化 JSON"（第二参数 true = 带缩进与换行，方便人眼阅读与 diff）
            string json = JsonUtility.ToJson(document, true);

            // ⑥ 写到工程根目录（Application.dataPath 指向 .../Assets，取其上一级即工程根）
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            string outputPath = Path.Combine(projectRoot, OutputFileName);

            try
            {
                // UTF-8 无 BOM，避免部分编辑器/工具读出来首字符乱码
                File.WriteAllText(outputPath, json, new UTF8Encoding(false));
            }
            catch (Exception exception)
            {
                Debug.LogError("[UI Exporter] 写入文件失败：" + exception);
                EditorUtility.DisplayDialog(
                    "UI Exporter",
                    "写入 UILayout.json 失败：" + exception.Message + "\n\n请检查工程目录的写权限或是否被其他程序占用。",
                    "确定");
                return false;
            }

            Debug.Log($"[UI Exporter] 导出成功：{outputPath}（共 {document.nodeCount} 个节点）");
            EditorUtility.DisplayDialog(
                "UI Exporter",
                $"导出成功\n\n文件：{outputPath}\n节点数：{document.nodeCount}",
                "好");
            return true;
        }

        // -----------------------------------------------------------------------------------------
        //  判断是否为顶层 Canvas（往上找父级，只要祖先里还有 Canvas 就不是顶层）
        // -----------------------------------------------------------------------------------------
        private static bool IsRootCanvas(Canvas canvas)
        {
            Transform parent = canvas.transform.parent;
            while (parent != null)
            {
                if (parent.GetComponent<Canvas>() != null)
                {
                    return false;
                }

                parent = parent.parent;
            }

            return true;
        }

        // -----------------------------------------------------------------------------------------
        //  递归遍历：深度优先，先记录当前物体，再处理子物体
        //  parentPath 用于拼出 "Canvas/HUD/HealthBar/Fill" 这种可读路径
        // -----------------------------------------------------------------------------------------
        private static void CollectNodesRecursively(Transform current, string parentPath, List<UILayoutNode> results)
        {
            // 只有挂了 RectTransform 的物体才算 UI 元素；没有的就跳过，但继续往子物体走
            RectTransform rectTransform = current as RectTransform;

            if (rectTransform != null)
            {
                string nodePath = string.IsNullOrEmpty(parentPath)
                    ? current.name
                    : parentPath + "/" + current.name;

                results.Add(new UILayoutNode
                {
                    name = current.name,
                    type = ResolveNodeType(rectTransform),
                    anchoredPosition = rectTransform.anchoredPosition,
                    sizeDelta = rectTransform.sizeDelta,
                    anchorMin = rectTransform.anchorMin,
                    anchorMax = rectTransform.anchorMax,
                    pivot = rectTransform.pivot,
                    path = nodePath
                });

                // 子物体继续沿用拼接后的完整路径
                parentPath = nodePath;
            }

            for (int i = 0; i < current.childCount; i++)
            {
                CollectNodesRecursively(current.GetChild(i), parentPath, results);
            }
        }

        // -----------------------------------------------------------------------------------------
        //  判断节点"类型"：按还原界面时的信息量从高到低依次判断，命中即返回
        // -----------------------------------------------------------------------------------------
        private static string ResolveNodeType(RectTransform rectTransform)
        {
            // 文本优先于图片：一个物体同时挂 Text 和 Image 时，文本信息更关键
            if (rectTransform.GetComponent<Text>() != null)
            {
                return "Text";
            }

            // TextMeshPro（UGUI 版）用"类型名"匹配，而不是直接写 TMPro 命名空间，
            // 这样工程里没装 TextMeshPro 时这份代码也不会编译报错
            Component[] components = rectTransform.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null)
                {
                    continue;
                }

                string typeName = component.GetType().Name;
                if (typeName == "TextMeshProUGUI" || typeName == "TextMeshPro")
                {
                    return "Text";
                }
            }

            if (rectTransform.GetComponent<Image>() != null)
            {
                return "Image";
            }

            if (rectTransform.GetComponent<RawImage>() != null)
            {
                return "RawImage";
            }

            if (rectTransform.GetComponent<Button>() != null)
            {
                return "Button";
            }

            if (rectTransform.GetComponent<Toggle>() != null)
            {
                return "Toggle";
            }

            if (rectTransform.GetComponent<Slider>() != null)
            {
                return "Slider";
            }

            if (rectTransform.GetComponent<ScrollRect>() != null)
            {
                return "ScrollRect";
            }

            if (rectTransform.GetComponent<InputField>() != null)
            {
                return "InputField";
            }

            if (rectTransform.GetComponent<Dropdown>() != null)
            {
                return "Dropdown";
            }

            if (rectTransform.GetComponent<Canvas>() != null)
            {
                return "Canvas";
            }

            // 纯布局用的空物体（容器、分隔线等）
            return "RectTransform";
        }
    }

    // =============================================================================================
    //  数据结构：JsonUtility 只能序列化 [Serializable] 类的 public 字段
    // =============================================================================================

    /// <summary>整份导出文档的根结构。</summary>
    [Serializable]
    public class UILayoutDocument
    {
        public string sceneName;
        public string unityVersion;
        public string exportedAt;
        public int canvasCount;
        public int nodeCount;
        public List<UILayoutNode> nodes;
    }

    /// <summary>单个 UI 节点的布局信息。Vector2 会被序列化为 {"x":..,"y":..}。</summary>
    [Serializable]
    public class UILayoutNode
    {
        public string name;
        public string type;

        // 相对锚点的位置偏移；stretch 锚点下它是"与锚框的偏差"，需要配合 anchorMin/anchorMax 才能还原
        public Vector2 anchoredPosition;

        // 宽高；stretch 锚点下是"相对锚框的差值"，等于 0 且锚框拉满时表示跟随父物体
        public Vector2 sizeDelta;

        // 锚框左下角，归一化坐标：父物体左下角 (0,0)，右上角 (1,1)
        public Vector2 anchorMin;

        // 锚框右上角；与 anchorMin 相同 = 点锚点（固定位置），不同 = 拉伸锚点
        public Vector2 anchorMax;

        // 轴心点（自身坐标系下的归一化点），决定 anchoredPosition 与旋转、缩放的基准
        public Vector2 pivot;

        // 层级路径，用来区分同名物体（比如一排全是 "Image"）
        public string path;
    }
}
