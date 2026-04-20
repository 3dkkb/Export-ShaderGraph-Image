using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

public sealed class ShaderGraphConnectionExporterWindow : EditorWindow
{
    private Shader shaderGraphAsset;
    private string outputFolderPath = string.Empty;
    private bool exportMarkdown = true;
    private bool exportPng = true;
    private bool exportSvg = true;
    private Vector2 scrollPosition;

    [MenuItem("Tools/Shader Graph/Connection Exporter")]
    private static void OpenWindow()
    {
        ShaderGraphConnectionExporterWindow window = GetWindow<ShaderGraphConnectionExporterWindow>("Shader Graph Exporter");
        window.minSize = new Vector2(560f, 340f);
        window.SyncSelection();
        window.Show();
    }

    [MenuItem("Assets/Shader Graph/Export Connection Docs", false, 2000)]
    private static void ExportSelectedShaderGraph()
    {
        string assetPath;
        if (!TryGetSelectedShaderGraphPath(out assetPath))
        {
            EditorUtility.DisplayDialog("Shader Graph Exporter", "请选择一个 .shadergraph 资源。", "确定");
            return;
        }

        string defaultOutputFolder = Path.GetDirectoryName(ShaderGraphConnectionExporter.GetAbsolutePath(assetPath));
        Export(assetPath, defaultOutputFolder, true, true, true);
    }

    [MenuItem("Assets/Shader Graph/Export Connection Docs", true)]
    private static bool ValidateExportSelectedShaderGraph()
    {
        string assetPath;
        return TryGetSelectedShaderGraphPath(out assetPath);
    }

    private const string PrefKeyOutputFolder = "ShaderGraphExporter_LastOutputFolder";

    private void OnEnable()
    {
        outputFolderPath = EditorPrefs.GetString(PrefKeyOutputFolder, string.Empty);
        SyncSelection();
    }

    private void OnDisable()
    {
        EditorPrefs.SetString(PrefKeyOutputFolder, outputFolderPath);
    }

    private void OnSelectionChange()
    {
        SyncSelection();
        Repaint();
    }

    private void OnGUI()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Shader Graph Connection Exporter", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "导出 Shader Graph 的节点连接信息。Markdown 会包含原始布局的 PNG/SVG 图片、Mermaid 连接图、节点表、连接表和属性表。",
            MessageType.Info);

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.BeginHorizontal();
        Shader newShader = (Shader)EditorGUILayout.ObjectField("Shader Graph", shaderGraphAsset, typeof(Shader), false);
        if (newShader != shaderGraphAsset)
        {
            if (newShader != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(newShader);
                if (ShaderGraphConnectionExporter.IsShaderGraphPath(assetPath))
                {
                    shaderGraphAsset = newShader;
                }
                else
                {
                    EditorUtility.DisplayDialog("Shader Graph Exporter", "选择框只能选取 .shadergraph 文件，请重新选择或点击 Browse 浏览。", "确定");
                }
            }
            else
            {
                shaderGraphAsset = null;
            }
        }
        if (GUILayout.Button("Browse...", GUILayout.Width(70)))
        {
            string startFolder = Application.dataPath;
            if (shaderGraphAsset != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(shaderGraphAsset);
                if (!string.IsNullOrEmpty(assetPath))
                {
                    startFolder = Path.GetDirectoryName(ShaderGraphConnectionExporter.GetAbsolutePath(assetPath));
                }
            }
            string selectedFile = EditorUtility.OpenFilePanelWithFilters("Select Shader Graph", startFolder, new string[] { "Shader Graph", "shadergraph" });
            if (!string.IsNullOrEmpty(selectedFile))
            {
                string relativePath = ShaderGraphConnectionExporter.GetProjectRelativePath(selectedFile);
                shaderGraphAsset = AssetDatabase.LoadAssetAtPath<Shader>(relativePath);
                GUI.changed = true;
            }
        }
        EditorGUILayout.EndHorizontal();
        if (EditorGUI.EndChangeCheck())
        {
            string selectedAssetPath = GetSelectedAssetPath(shaderGraphAsset);
            if (ShaderGraphConnectionExporter.IsShaderGraphPath(selectedAssetPath) && string.IsNullOrEmpty(outputFolderPath))
            {
                outputFolderPath = Path.GetDirectoryName(ShaderGraphConnectionExporter.GetAbsolutePath(selectedAssetPath));
                EditorPrefs.SetString(PrefKeyOutputFolder, outputFolderPath);
            }
        }

        string currentAssetPath = GetSelectedAssetPath(shaderGraphAsset);
        bool isValidShaderGraph = ShaderGraphConnectionExporter.IsShaderGraphPath(currentAssetPath);

        using (new EditorGUI.DisabledScope(!isValidShaderGraph))
        {
            EditorGUILayout.LabelField("Source Path", string.IsNullOrEmpty(currentAssetPath) ? "未选择" : currentAssetPath);
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Output", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Folder", string.IsNullOrEmpty(outputFolderPath) ? "(默认导出到 Shader Graph 同目录)" : outputFolderPath);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Use Shader Graph Folder"))
        {
            if (isValidShaderGraph)
            {
                outputFolderPath = Path.GetDirectoryName(ShaderGraphConnectionExporter.GetAbsolutePath(currentAssetPath));
                EditorPrefs.SetString(PrefKeyOutputFolder, outputFolderPath);
            }
        }

        if (GUILayout.Button("Choose Folder..."))
        {
            string startFolder = outputFolderPath;
            if (string.IsNullOrEmpty(startFolder))
            {
                startFolder = EditorPrefs.GetString(PrefKeyOutputFolder, string.Empty);
                if (string.IsNullOrEmpty(startFolder) && isValidShaderGraph)
                {
                    startFolder = Path.GetDirectoryName(ShaderGraphConnectionExporter.GetAbsolutePath(currentAssetPath));
                }
            }

            string chosenFolder = EditorUtility.OpenFolderPanel("Choose Export Folder", startFolder, string.Empty);
            if (!string.IsNullOrEmpty(chosenFolder))
            {
                outputFolderPath = chosenFolder;
                EditorPrefs.SetString(PrefKeyOutputFolder, outputFolderPath);
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Formats", EditorStyles.boldLabel);
        exportMarkdown = EditorGUILayout.ToggleLeft("Markdown (.md) with Mermaid graph", exportMarkdown);
        exportPng = EditorGUILayout.ToggleLeft("Rendered PNG graph (.png, rasterized layout)", exportPng);
        exportSvg = EditorGUILayout.ToggleLeft("Rendered SVG graph (.svg, scalable vector layout)", exportSvg);

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(!isValidShaderGraph || (!exportMarkdown && !exportPng && !exportSvg)))
        {
            if (GUILayout.Button("Export", GUILayout.Height(32f)))
            {
                Export(currentAssetPath, outputFolderPath, exportMarkdown, exportPng, exportSvg);
            }
        }

        EditorGUILayout.EndScrollView();
    }

    private void SyncSelection()
    {
        string assetPath;
        if (!TryGetSelectedShaderGraphPath(out assetPath))
        {
            return;
        }

        shaderGraphAsset = AssetDatabase.LoadAssetAtPath<Shader>(assetPath);
        if (string.IsNullOrEmpty(outputFolderPath))
        {
            outputFolderPath = Path.GetDirectoryName(ShaderGraphConnectionExporter.GetAbsolutePath(assetPath));
        }
    }

    private static void Export(string assetPath, string outputFolderPath, bool exportMarkdown, bool exportPng, bool exportSvg)
    {
        try
        {
            ShaderGraphExportResult result = ShaderGraphConnectionExporter.Export(assetPath, outputFolderPath, exportMarkdown, exportPng, exportSvg);
            StringBuilder messageBuilder = new StringBuilder();

            messageBuilder.AppendLine("导出完成：");
            for (int index = 0; index < result.FilePaths.Count; index++)
            {
                messageBuilder.AppendLine(result.FilePaths[index]);
            }

            Debug.Log(messageBuilder.ToString());
            EditorUtility.DisplayDialog("Shader Graph Exporter", messageBuilder.ToString(), "确定");

            if (result.ShouldRefreshAssetDatabase)
            {
                AssetDatabase.Refresh();
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("Shader Graph Exporter", exception.Message, "确定");
        }
    }

    private static bool TryGetSelectedShaderGraphPath(out string assetPath)
    {
        assetPath = GetSelectedAssetPath(Selection.activeObject);
        return ShaderGraphConnectionExporter.IsShaderGraphPath(assetPath);
    }

    private static string GetSelectedAssetPath(UnityEngine.Object asset)
    {
        if (asset == null)
        {
            return string.Empty;
        }

        return AssetDatabase.GetAssetPath(asset);
    }
}

internal static class ShaderGraphConnectionExporter
{
    internal static ShaderGraphExportResult Export(string assetPath, string outputFolderPath, bool exportMarkdown, bool exportPng, bool exportSvg)
    {
        if (!IsShaderGraphPath(assetPath))
        {
            throw new InvalidOperationException("请选择一个有效的 .shadergraph 文件。");
        }

        if (!exportMarkdown && !exportPng && !exportSvg)
        {
            throw new InvalidOperationException("至少选择一种导出格式。");
        }

        ShaderGraphDocument document = ShaderGraphParser.Parse(assetPath);
        string finalOutputFolder = string.IsNullOrEmpty(outputFolderPath)
            ? Path.GetDirectoryName(GetAbsolutePath(assetPath))
            : Path.GetFullPath(outputFolderPath);

        if (string.IsNullOrEmpty(finalOutputFolder))
        {
            throw new InvalidOperationException("无法解析导出目录。");
        }

        Directory.CreateDirectory(finalOutputFolder);

        List<string> exportedFiles = new List<string>();
        string exportBaseName = Path.GetFileNameWithoutExtension(assetPath) + "_connections";
        string pngFileName = exportBaseName + ".png";
        string svgFileName = exportBaseName + ".svg";
        string pngPath = Path.Combine(finalOutputFolder, pngFileName);
        string svgPath = Path.Combine(finalOutputFolder, svgFileName);

        if (exportMarkdown)
        {
            string markdownPath = Path.Combine(finalOutputFolder, exportBaseName + ".md");
            string previewImage = string.Empty;
            if (exportSvg) previewImage = svgFileName;
            else if (exportPng) previewImage = pngFileName;
            
            File.WriteAllText(markdownPath, ShaderGraphMarkdownWriter.Write(document, previewImage), new UTF8Encoding(false));
            exportedFiles.Add(markdownPath);
        }

        if (exportPng)
        {
            ShaderGraphPngWriter.Write(document, pngPath);
            exportedFiles.Add(pngPath);
        }

        if (exportSvg)
        {
            ShaderGraphSvgWriter.Write(document, svgPath);
            exportedFiles.Add(svgPath);
        }

        bool shouldRefreshAssetDatabase = exportedFiles.Any(IsPathInsideAssetsFolder);
        return new ShaderGraphExportResult(exportedFiles, shouldRefreshAssetDatabase);
    }

    internal static bool IsShaderGraphPath(string assetPath)
    {
        return !string.IsNullOrEmpty(assetPath) && assetPath.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase);
    }

    internal static string GetAbsolutePath(string assetPath)
    {
        if (Path.IsPathRooted(assetPath))
        {
            return Path.GetFullPath(assetPath);
        }

        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        return Path.GetFullPath(Path.Combine(projectRoot, assetPath));
    }

    internal static string GetProjectRelativePath(string absolutePath)
    {
        string normalizedAbsolutePath = Path.GetFullPath(absolutePath).Replace('\\', '/');
        string normalizedProjectRoot = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)).Replace('\\', '/');

        if (!normalizedAbsolutePath.StartsWith(normalizedProjectRoot, StringComparison.OrdinalIgnoreCase))
        {
            return normalizedAbsolutePath;
        }

        string relativePath = normalizedAbsolutePath.Substring(normalizedProjectRoot.Length).TrimStart('/');
        return relativePath.Replace('\\', '/');
    }

    private static bool IsPathInsideAssetsFolder(string absolutePath)
    {
        string normalizedAbsolutePath = Path.GetFullPath(absolutePath).Replace('\\', '/');
        string assetsRoot = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
        return normalizedAbsolutePath.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase);
    }
}

internal static class ShaderGraphParser
{
    internal static ShaderGraphDocument Parse(string assetPath)
    {
        string absolutePath = ShaderGraphConnectionExporter.GetAbsolutePath(assetPath);
        List<JObject> serializedObjects = LoadSerializedObjects(absolutePath);
        Dictionary<string, JObject> objectMap = serializedObjects
            .Where(HasObjectId)
            .GroupBy(GetObjectId)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);

        JObject graphDataObject = serializedObjects.FirstOrDefault(objectData => GetSimpleTypeName(objectData) == "GraphData");
        if (graphDataObject == null)
        {
            throw new InvalidOperationException("未在 .shadergraph 中找到 GraphData。");
        }

        Dictionary<string, ShaderGraphNamedReference> propertyMap = BuildReferenceMap(graphDataObject["m_Properties"], objectMap);
        Dictionary<string, ShaderGraphNamedReference> keywordMap = BuildReferenceMap(graphDataObject["m_Keywords"], objectMap);
        Dictionary<string, ShaderGraphNamedReference> dropdownMap = BuildReferenceMap(graphDataObject["m_Dropdowns"], objectMap);

        List<ShaderGraphNode> nodes = BuildNodes(graphDataObject["m_Nodes"], objectMap, propertyMap, keywordMap, dropdownMap);
        Dictionary<string, string> blockToContextMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> blockToSlotMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        ProcessContext(graphDataObject, "m_VertexContext", "Vertex", nodes, blockToContextMap, blockToSlotMap);
        ProcessContext(graphDataObject, "m_FragmentContext", "Fragment", nodes, blockToContextMap, blockToSlotMap);

        Dictionary<string, ShaderGraphNode> nodeMap = nodes.ToDictionary(node => node.ObjectId, StringComparer.OrdinalIgnoreCase);

        AssignNodeIndexes(nodes);

        List<ShaderGraphEdge> edges = BuildEdges(graphDataObject["m_Edges"], nodeMap, blockToContextMap, blockToSlotMap);
        List<ShaderGraphNamedReference> properties = propertyMap.Values.OrderBy(reference => reference.Name, StringComparer.OrdinalIgnoreCase).ToList();

        int shaderGraphVersion = graphDataObject.Value<int?>("m_SGVersion") ?? 0;
        return new ShaderGraphDocument(
            Path.GetFileNameWithoutExtension(assetPath),
            assetPath.Replace('\\', '/'),
            shaderGraphVersion,
            nodes,
            edges,
            properties);
    }

    private static void ProcessContext(JObject graphDataObject, string contextKey, string contextName, List<ShaderGraphNode> nodes, Dictionary<string, string> blockToContextMap, Dictionary<string, int> blockToSlotMap)
    {
        JToken contextToken = graphDataObject[contextKey];
        if (contextToken == null) return;

        JToken blocksToken = contextToken["m_Blocks"];
        if (blocksToken == null) return;

        JObject contextObj = contextToken as JObject;
        Rect position = ReadPosition(contextObj);

        List<ShaderGraphSlot> mergedSlots = new List<ShaderGraphSlot>();
        string masterNodeId = contextKey + "Node";
        int slotIndex = 0;

        foreach (JToken blockToken in blocksToken)
        {
            string blockId = blockToken.Value<string>("m_Id");
            if (string.IsNullOrEmpty(blockId)) continue;

            ShaderGraphNode blockNode = nodes.FirstOrDefault(n => n.ObjectId == blockId);
            if (blockNode != null)
            {
                nodes.Remove(blockNode);
                blockToContextMap[blockId] = masterNodeId;

                foreach (ShaderGraphSlot slot in blockNode.Slots)
                {
                    int newSlotId = slotIndex++;
                    blockToSlotMap[blockId + "_" + slot.Id] = newSlotId;
                    string slotName = blockNode.DisplayName;
                    if (slotName.StartsWith("VertexDescription.")) slotName = slotName.Substring("VertexDescription.".Length);
                    if (slotName.StartsWith("SurfaceDescription.")) slotName = slotName.Substring("SurfaceDescription.".Length);
                    
                    mergedSlots.Add(new ShaderGraphSlot(
                        blockId,
                        newSlotId,
                        slotName,
                        slot.TypeName,
                        slot.Direction,
                        newSlotId));
                }
            }
        }

        if (mergedSlots.Count > 0)
        {
            ShaderGraphNode masterNode = new ShaderGraphNode(
                masterNodeId,
                contextName,
                "ContextData",
                position,
                mergedSlots);
            nodes.Add(masterNode);
        }
    }

    private static List<JObject> LoadSerializedObjects(string absolutePath)
    {
        List<JObject> serializedObjects = new List<JObject>();

        using (StreamReader streamReader = File.OpenText(absolutePath))
        using (JsonTextReader jsonReader = new JsonTextReader(streamReader))
        {
            jsonReader.SupportMultipleContent = true;

            while (jsonReader.Read())
            {
                if (jsonReader.TokenType == JsonToken.Comment)
                {
                    continue;
                }

                JToken token = JToken.ReadFrom(jsonReader);
                JObject serializedObject = token as JObject;
                if (serializedObject != null)
                {
                    serializedObjects.Add(serializedObject);
                }
            }
        }

        return serializedObjects;
    }

    private static List<ShaderGraphNode> BuildNodes(
        JToken nodeReferenceToken,
        Dictionary<string, JObject> objectMap,
        Dictionary<string, ShaderGraphNamedReference> propertyMap,
        Dictionary<string, ShaderGraphNamedReference> keywordMap,
        Dictionary<string, ShaderGraphNamedReference> dropdownMap)
    {
        List<ShaderGraphNode> nodes = new List<ShaderGraphNode>();

        foreach (string nodeId in ReadReferenceIds(nodeReferenceToken))
        {
            JObject nodeObject;
            if (!objectMap.TryGetValue(nodeId, out nodeObject))
            {
                continue;
            }

            Rect position = ReadPosition(nodeObject);
            List<ShaderGraphSlot> slots = BuildSlots(nodeObject["m_Slots"], objectMap);
            string typeName = GetSimpleTypeName(nodeObject);
            string displayName = ResolveNodeDisplayName(nodeObject, propertyMap, keywordMap, dropdownMap);

            ShaderGraphNode node = new ShaderGraphNode(
                nodeId,
                displayName,
                typeName,
                position,
                slots);

            nodes.Add(node);
        }

        return nodes
            .OrderBy(node => node.Position.x)
            .ThenBy(node => node.Position.y)
            .ThenBy(node => node.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<ShaderGraphSlot> BuildSlots(JToken slotReferenceToken, Dictionary<string, JObject> objectMap)
    {
        List<ShaderGraphSlot> slots = new List<ShaderGraphSlot>();
        int visualIndex = 0;

        foreach (string slotObjectId in ReadReferenceIds(slotReferenceToken))
        {
            JObject slotObject;
            if (!objectMap.TryGetValue(slotObjectId, out slotObject))
            {
                continue;
            }

            int slotId = slotObject.Value<int?>("m_Id") ?? -1;
            string displayName = slotObject.Value<string>("m_DisplayName");
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = slotObject.Value<string>("m_ShaderOutputName");
            }

            if (string.IsNullOrEmpty(displayName))
            {
                displayName = "Slot " + slotId.ToString(CultureInfo.InvariantCulture);
            }

            int slotTypeValue = slotObject.Value<int?>("m_SlotType") ?? 0;
            ShaderGraphSlotDirection direction = slotTypeValue == 1
                ? ShaderGraphSlotDirection.Output
                : ShaderGraphSlotDirection.Input;

            slots.Add(new ShaderGraphSlot(
                slotObjectId,
                slotId,
                displayName,
                GetSimpleTypeName(slotObject),
                direction,
                visualIndex));

            visualIndex++;
        }

        return slots;
    }

    private static List<ShaderGraphEdge> BuildEdges(JToken edgeToken, Dictionary<string, ShaderGraphNode> nodeMap, Dictionary<string, string> blockToContextMap, Dictionary<string, int> blockToSlotMap)
    {
        List<ShaderGraphEdge> edges = new List<ShaderGraphEdge>();
        JArray edgeArray = edgeToken as JArray;
        if (edgeArray == null)
        {
            return edges;
        }

        int index = 1;
        foreach (JToken edgeEntry in edgeArray)
        {
            string outputNodeId = edgeEntry.SelectToken("m_OutputSlot.m_Node.m_Id") != null
                ? edgeEntry.SelectToken("m_OutputSlot.m_Node.m_Id").Value<string>()
                : string.Empty;
            int outputSlotId = edgeEntry.SelectToken("m_OutputSlot.m_SlotId") != null
                ? edgeEntry.SelectToken("m_OutputSlot.m_SlotId").Value<int>()
                : -1;

            string inputNodeId = edgeEntry.SelectToken("m_InputSlot.m_Node.m_Id") != null
                ? edgeEntry.SelectToken("m_InputSlot.m_Node.m_Id").Value<string>()
                : string.Empty;
            int inputSlotId = edgeEntry.SelectToken("m_InputSlot.m_SlotId") != null
                ? edgeEntry.SelectToken("m_InputSlot.m_SlotId").Value<int>()
                : -1;

            string origOutputNodeId = outputNodeId;
            if (blockToContextMap.TryGetValue(origOutputNodeId, out string masterOutputNodeId))
            {
                outputNodeId = masterOutputNodeId;
                if (blockToSlotMap.TryGetValue(origOutputNodeId + "_" + outputSlotId, out int masterOutputSlotId))
                {
                    outputSlotId = masterOutputSlotId;
                }
            }

            string origInputNodeId = inputNodeId;
            if (blockToContextMap.TryGetValue(origInputNodeId, out string masterInputNodeId))
            {
                inputNodeId = masterInputNodeId;
                if (blockToSlotMap.TryGetValue(origInputNodeId + "_" + inputSlotId, out int masterInputSlotId))
                {
                    inputSlotId = masterInputSlotId;
                }
            }

            ShaderGraphNode outputNode;
            nodeMap.TryGetValue(outputNodeId, out outputNode);

            ShaderGraphNode inputNode;
            nodeMap.TryGetValue(inputNodeId, out inputNode);

            ShaderGraphSlot outputSlot = outputNode != null ? outputNode.FindSlot(outputSlotId) : null;
            ShaderGraphSlot inputSlot = inputNode != null ? inputNode.FindSlot(inputSlotId) : null;

            edges.Add(new ShaderGraphEdge(
                index,
                outputNode,
                inputNode,
                outputNodeId,
                inputNodeId,
                outputSlotId,
                inputSlotId,
                outputSlot != null ? outputSlot.DisplayName : "Slot " + outputSlotId.ToString(CultureInfo.InvariantCulture),
                inputSlot != null ? inputSlot.DisplayName : "Slot " + inputSlotId.ToString(CultureInfo.InvariantCulture)));

            index++;
        }

        return edges;
    }

    private static Dictionary<string, ShaderGraphNamedReference> BuildReferenceMap(JToken referenceToken, Dictionary<string, JObject> objectMap)
    {
        Dictionary<string, ShaderGraphNamedReference> referenceMap = new Dictionary<string, ShaderGraphNamedReference>(StringComparer.OrdinalIgnoreCase);

        foreach (string objectId in ReadReferenceIds(referenceToken))
        {
            JObject referenceObject;
            if (!objectMap.TryGetValue(objectId, out referenceObject))
            {
                continue;
            }

            string name = ResolveReadableObjectName(referenceObject);
            referenceMap[objectId] = new ShaderGraphNamedReference(
                objectId,
                name,
                GetSimpleTypeName(referenceObject),
                referenceObject.Value<string>("m_DefaultReferenceName"),
                referenceObject.SelectToken("m_Guid.m_GuidSerialized") != null
                    ? referenceObject.SelectToken("m_Guid.m_GuidSerialized").Value<string>()
                    : string.Empty);
        }

        return referenceMap;
    }

    private static string ResolveNodeDisplayName(
        JObject nodeObject,
        Dictionary<string, ShaderGraphNamedReference> propertyMap,
        Dictionary<string, ShaderGraphNamedReference> keywordMap,
        Dictionary<string, ShaderGraphNamedReference> dropdownMap)
    {
        ShaderGraphNamedReference reference;
        if (TryResolveNodeReference(nodeObject, "m_Property", propertyMap, out reference))
        {
            return "Property: " + reference.Name;
        }

        if (TryResolveNodeReference(nodeObject, "m_Keyword", keywordMap, out reference))
        {
            return "Keyword: " + reference.Name;
        }

        if (TryResolveNodeReference(nodeObject, "m_Dropdown", dropdownMap, out reference))
        {
            return "Dropdown: " + reference.Name;
        }

        string name = nodeObject.Value<string>("m_Name");
        if (string.IsNullOrEmpty(name) || name == "Property" || name == "Keyword" || name == "Dropdown")
        {
            name = nodeObject.Value<string>("m_DisplayName");
        }

        if (string.IsNullOrEmpty(name))
        {
            name = nodeObject.Value<string>("m_SerializedDescriptor");
        }

        if (string.IsNullOrEmpty(name))
        {
            name = GetSimpleTypeName(nodeObject);
        }

        return name;
    }

    private static bool TryResolveNodeReference(
        JObject nodeObject,
        string fieldName,
        Dictionary<string, ShaderGraphNamedReference> referenceMap,
        out ShaderGraphNamedReference reference)
    {
        reference = null;
        string referenceId = nodeObject.SelectToken(fieldName + ".m_Id") != null
            ? nodeObject.SelectToken(fieldName + ".m_Id").Value<string>()
            : string.Empty;

        return !string.IsNullOrEmpty(referenceId) && referenceMap.TryGetValue(referenceId, out reference);
    }

    private static string ResolveReadableObjectName(JObject objectData)
    {
        string name = objectData.Value<string>("m_Name");
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        name = objectData.Value<string>("m_DisplayName");
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        name = objectData.Value<string>("m_Path");
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        name = objectData.Value<string>("m_DefaultReferenceName");
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        return GetSimpleTypeName(objectData);
    }

    private static void AssignNodeIndexes(List<ShaderGraphNode> nodes)
    {
        for (int index = 0; index < nodes.Count; index++)
        {
            nodes[index].Index = index + 1;
            nodes[index].GraphId = "N" + (index + 1).ToString("00", CultureInfo.InvariantCulture);
        }
    }

    private static IEnumerable<string> ReadReferenceIds(JToken referenceArrayToken)
    {
        JArray referenceArray = referenceArrayToken as JArray;
        if (referenceArray == null)
        {
            yield break;
        }

        foreach (JToken referenceToken in referenceArray)
        {
            JToken idToken = referenceToken["m_Id"];
            if (idToken == null)
            {
                continue;
            }

            string id = idToken.Value<string>();
            if (!string.IsNullOrEmpty(id))
            {
                yield return id;
            }
        }
    }

    private static Rect ReadPosition(JObject objectData)
    {
        JToken positionToken = objectData.SelectToken("m_DrawState.m_Position") ?? objectData["m_Position"];
        if (positionToken == null)
        {
            return new Rect(0f, 0f, 0f, 0f);
        }

        return new Rect(
            positionToken.Value<float?>("x") ?? 0f,
            positionToken.Value<float?>("y") ?? 0f,
            positionToken.Value<float?>("width") ?? 0f,
            positionToken.Value<float?>("height") ?? 0f);
    }

    private static bool HasObjectId(JObject objectData)
    {
        return !string.IsNullOrEmpty(GetObjectId(objectData));
    }

    private static string GetObjectId(JObject objectData)
    {
        return objectData.Value<string>("m_ObjectId");
    }

    private static string GetSimpleTypeName(JObject objectData)
    {
        string fullTypeName = objectData.Value<string>("m_Type");
        if (string.IsNullOrEmpty(fullTypeName))
        {
            return "Unknown";
        }

        int lastDotIndex = fullTypeName.LastIndexOf('.');
        return lastDotIndex >= 0 ? fullTypeName.Substring(lastDotIndex + 1) : fullTypeName;
    }
}

internal static class ShaderGraphMarkdownWriter
{
    internal static string Write(ShaderGraphDocument document, string renderedSvgFileName)
    {
        StringBuilder builder = new StringBuilder(4096);
        builder.AppendLine("# Shader Graph Connection Report");
        builder.AppendLine();
        builder.AppendLine("- Graph: `" + EscapeInlineCode(document.GraphName) + "`");
        builder.AppendLine("- Source: `" + EscapeInlineCode(document.AssetPath) + "`");
        builder.AppendLine("- Shader Graph Version: `" + document.ShaderGraphVersion.ToString(CultureInfo.InvariantCulture) + "`");
        builder.AppendLine("- Export Time: `" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "`");
        builder.AppendLine("- Nodes: `" + document.Nodes.Count.ToString(CultureInfo.InvariantCulture) + "`");
        builder.AppendLine("- Edges: `" + document.Edges.Count.ToString(CultureInfo.InvariantCulture) + "`");
        builder.AppendLine("- Properties: `" + document.Properties.Count.ToString(CultureInfo.InvariantCulture) + "`");
        builder.AppendLine();

        if (!string.IsNullOrEmpty(renderedSvgFileName))
        {
            builder.AppendLine("## Rendered Graph");
            builder.AppendLine();
            builder.AppendLine("![" + EscapeMarkdownText(document.GraphName) + "](<" + renderedSvgFileName.Replace("\\", "/") + ">)");
            builder.AppendLine();
        }

        builder.AppendLine("## Mermaid Graph");
        builder.AppendLine();
        builder.AppendLine("```mermaid");
        builder.AppendLine("flowchart LR");

        foreach (ShaderGraphNode node in document.Nodes)
        {
            builder.AppendLine("    " + node.GraphId + "[\"" + EscapeMermaidLabel(BuildMermaidNodeLabel(node)) + "\"]");
        }

        foreach (IGrouping<string, ShaderGraphEdge> edgeGroup in document.Edges
                     .Where(edge => edge.OutputNode != null && edge.InputNode != null)
                     .GroupBy(edge => edge.OutputNode.GraphId + "->" + edge.InputNode.GraphId))
        {
            ShaderGraphEdge firstEdge = edgeGroup.First();
            string edgeExpression = edgeGroup.Count() > 1
                ? " -->|" + edgeGroup.Count().ToString(CultureInfo.InvariantCulture) + " links| "
                : " --> ";

            builder.AppendLine("    " + firstEdge.OutputNode.GraphId + edgeExpression + firstEdge.InputNode.GraphId);
        }

        builder.AppendLine("```");
        builder.AppendLine();

        builder.AppendLine("## Nodes");
        builder.AppendLine();
        builder.AppendLine("| # | Name | Type | ObjectId | Position |");
        builder.AppendLine("| --- | --- | --- | --- | --- |");
        foreach (ShaderGraphNode node in document.Nodes)
        {
            builder.AppendLine("| "
                               + node.Index.ToString(CultureInfo.InvariantCulture)
                               + " | "
                               + EscapeMarkdownTable(node.DisplayName)
                               + " | `"
                               + EscapeInlineCode(node.TypeName)
                               + "` | `"
                               + EscapeInlineCode(ShortId(node.ObjectId))
                               + "` | `("
                               + node.Position.x.ToString("0.##", CultureInfo.InvariantCulture)
                               + ", "
                               + node.Position.y.ToString("0.##", CultureInfo.InvariantCulture)
                               + ")` |");
        }

        builder.AppendLine();
        builder.AppendLine("## Connections");
        builder.AppendLine();
        builder.AppendLine("| # | From | Out Slot | To | In Slot |");
        builder.AppendLine("| --- | --- | --- | --- | --- |");
        foreach (ShaderGraphEdge edge in document.Edges)
        {
            builder.AppendLine("| "
                               + edge.Index.ToString(CultureInfo.InvariantCulture)
                               + " | "
                               + EscapeMarkdownTable(BuildNodeReference(edge.OutputNode, edge.OutputNodeId))
                               + " | "
                               + EscapeMarkdownTable(edge.OutputSlotName)
                               + " | "
                               + EscapeMarkdownTable(BuildNodeReference(edge.InputNode, edge.InputNodeId))
                               + " | "
                               + EscapeMarkdownTable(edge.InputSlotName)
                               + " |");
        }

        builder.AppendLine();
        builder.AppendLine("## Properties");
        builder.AppendLine();
        builder.AppendLine("| Name | Type | Reference Name | Guid |");
        builder.AppendLine("| --- | --- | --- | --- |");
        foreach (ShaderGraphNamedReference property in document.Properties)
        {
            builder.AppendLine("| "
                               + EscapeMarkdownTable(property.Name)
                               + " | `"
                               + EscapeInlineCode(property.TypeName)
                               + "` | `"
                               + EscapeInlineCode(string.IsNullOrEmpty(property.ReferenceName) ? "-" : property.ReferenceName)
                               + "` | `"
                               + EscapeInlineCode(string.IsNullOrEmpty(property.Guid) ? "-" : property.Guid)
                               + "` |");
        }

        return builder.ToString();
    }

    private static string BuildMermaidNodeLabel(ShaderGraphNode node)
    {
        return node.GraphId + ": " + node.DisplayName + "<br/>" + node.TypeName;
    }

    private static string BuildNodeReference(ShaderGraphNode node, string nodeId)
    {
        if (node != null)
        {
            return node.GraphId + " " + node.DisplayName;
        }

        return "MissingNode " + ShortId(nodeId);
    }

    private static string ShortId(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= 8)
        {
            return value;
        }

        return value.Substring(0, 8);
    }

    private static string EscapeMermaidLabel(string value)
    {
        return value
            .Replace("\r", string.Empty)
            .Replace("\n", "<br/>")
            .Replace("\\", "/")
            .Replace("\"", "'")
            .Replace("[", "(")
            .Replace("]", ")")
            .Replace("{", "(")
            .Replace("}", ")")
            .Replace("|", "/");
    }

    private static string EscapeMarkdownTable(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "-";
        }

        return value
            .Replace("\r", " ")
            .Replace("\n", "<br/>")
            .Replace("|", "\\|");
    }

    private static string EscapeMarkdownText(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "Shader Graph";
        }

        return value.Replace("[", "\\[").Replace("]", "\\]");
    }

    private static string EscapeInlineCode(string value)
    {
        return string.IsNullOrEmpty(value) ? "-" : value.Replace("`", "'");
    }
}

internal static class ShaderGraphPngWriter
{
    private const float CanvasPadding = 48f;
    private const float MaxCanvasDimension = 4096f;

    private static readonly Color32 BackgroundColor = new Color32(28, 30, 34, 255);
    private static readonly Color32 GridMinorColor = new Color32(38, 41, 46, 255);
    private static readonly Color32 GridMajorColor = new Color32(50, 54, 61, 255);
    private static readonly Color32 EdgeColor = new Color32(68, 192, 255, 255);
    private static readonly Color32 NodeFillColor = new Color32(43, 46, 52, 255);
    private static readonly Color32 NodeHeaderColor = new Color32(62, 68, 79, 255);
    private static readonly Color32 NodeBorderColor = new Color32(110, 118, 132, 255);
    private static readonly Color32 InputSlotColor = new Color32(116, 235, 213, 255);
    private static readonly Color32 OutputSlotColor = new Color32(90, 170, 255, 255);
    private static readonly Color32 TitleColor = new Color32(241, 245, 249, 255);
    private static readonly Color32 SecondaryTextColor = new Color32(166, 175, 189, 255);
    private static readonly Color32 BadgeFillColor = new Color32(14, 165, 233, 255);

    private static Color32 GetIndexColor(int index)
    {
        Color32[] colors = new Color32[]
        {
            new Color32(239, 68, 68, 255),   // Red
            new Color32(34, 197, 94, 255),   // Green
            new Color32(59, 130, 246, 255),  // Blue
            new Color32(234, 179, 8, 255),   // Yellow
            new Color32(168, 85, 247, 255),  // Purple
            new Color32(236, 72, 153, 255),  // Pink
            new Color32(20, 184, 166, 255),  // Teal
            new Color32(249, 115, 22, 255),  // Orange
        };
        return colors[index % colors.Length];
    }

    private static Color32 GetSlotColor(string typeName)
    {
        if (string.IsNullOrEmpty(typeName)) return new Color32(132, 228, 231, 255);
        if (typeName.IndexOf("Vector1", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Float", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("1", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(132, 228, 231, 255);
        if (typeName.IndexOf("Vector2", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("UV", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("2", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(154, 239, 146, 255);
        if (typeName.IndexOf("Vector3", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("3", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(243, 239, 131, 255);
        if (typeName.IndexOf("Vector4", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Color", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("4", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(255, 139, 139, 255);
        if (typeName.IndexOf("Texture2D", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Texture", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(255, 139, 139, 255);
        if (typeName.IndexOf("Boolean", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(194, 139, 255, 255);
        return new Color32(132, 228, 231, 255);
    }

    private static Vector2 EvaluateBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float u = 1f - t;
        float tt = t * t;
        float uu = u * u;
        float uuu = uu * u;
        float ttt = tt * t;
        Vector2 p = uuu * p0;
        p += 3f * uu * t * p1;
        p += 3f * u * tt * p2;
        p += ttt * p3;
        return p;
    }

    internal static void Write(ShaderGraphDocument document, string pngPath)
    {
        List<ShaderGraphCanvasNodeLayout> layouts = ShaderGraphLayoutBuilder.Build(document);
        Rect bounds = CalculateBounds(layouts);
        float logicalWidth = Mathf.Max(640f, bounds.width + CanvasPadding * 2f);
        float logicalHeight = Mathf.Max(360f, bounds.height + CanvasPadding * 2f);
        float scale = Mathf.Min(1f, MaxCanvasDimension / Mathf.Max(logicalWidth, logicalHeight));

        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
        {
            scale = 1f;
        }

        int pixelWidth = Mathf.Max(1, Mathf.CeilToInt(logicalWidth * scale));
        int pixelHeight = Mathf.Max(1, Mathf.CeilToInt(logicalHeight * scale));

        using (SystemDrawingPngCanvas canvas = SystemDrawingPngCanvas.Create(pixelWidth, pixelHeight))
        {
            DrawBackground(canvas, pixelWidth, pixelHeight, scale);

            Dictionary<string, ShaderGraphCanvasNodeLayout> layoutMap = layouts.ToDictionary(layout => layout.Node.ObjectId, StringComparer.OrdinalIgnoreCase);

            var outgoingGroup = document.Edges
                .Where(e => e.OutputNode != null && e.InputNode != null && layoutMap.ContainsKey(e.OutputNode.ObjectId) && layoutMap.ContainsKey(e.InputNode.ObjectId))
                .GroupBy(e => e.OutputNode.ObjectId + "_" + e.OutputSlotId)
                .ToDictionary(g => g.Key, g => g.OrderBy(e => layoutMap[e.InputNode.ObjectId].GetAnchor(e.InputSlotId, ShaderGraphSlotDirection.Input).y).ToList());

            var nodeOutgoingEdges = document.Edges
                .Where(e => e.OutputNode != null && e.InputNode != null && layoutMap.ContainsKey(e.OutputNode.ObjectId) && layoutMap.ContainsKey(e.InputNode.ObjectId))
                .GroupBy(e => e.OutputNode.ObjectId)
                .ToDictionary(g => g.Key, g => g.OrderBy(e => layoutMap[e.OutputNode.ObjectId].GetAnchor(e.OutputSlotId, ShaderGraphSlotDirection.Output).y)
                                                .ThenBy(e => layoutMap[e.InputNode.ObjectId].GetAnchor(e.InputSlotId, ShaderGraphSlotDirection.Input).y).ToList());

            foreach (ShaderGraphEdge edge in document.Edges)
            {
                ShaderGraphCanvasNodeLayout outputLayout;
                ShaderGraphCanvasNodeLayout inputLayout;
                if (edge.OutputNode == null
                    || edge.InputNode == null
                    || !layoutMap.TryGetValue(edge.OutputNode.ObjectId, out outputLayout)
                    || !layoutMap.TryGetValue(edge.InputNode.ObjectId, out inputLayout))
                {
                    continue;
                }

                ShaderGraphSlot outputSlot = null;
                for (int i = 0; i < outputLayout.OutputSlots.Count; i++)
                {
                    if (outputLayout.OutputSlots[i].Id == edge.OutputSlotId)
                    {
                        outputSlot = outputLayout.OutputSlots[i];
                        break;
                    }
                }
                
                Color32 dynamicEdgeColor = outputSlot != null ? GetSlotColor(outputSlot.TypeName) : EdgeColor;

                Vector2 start = TransformPoint(outputLayout.GetAnchor(edge.OutputSlotId, ShaderGraphSlotDirection.Output), bounds, scale);
                Vector2 end = TransformPoint(inputLayout.GetAnchor(edge.InputSlotId, ShaderGraphSlotDirection.Input), bounds, scale);
                
                string groupKey = edge.OutputNode.ObjectId + "_" + edge.OutputSlotId;
                int siblingIndex = 0;
                int totalSiblings = 1;
                List<ShaderGraphEdge> siblings;
                if (outgoingGroup.TryGetValue(groupKey, out siblings))
                {
                    siblingIndex = siblings.IndexOf(edge);
                    totalSiblings = siblings.Count;
                }

                float distance = Vector2.Distance(start, end);
                float baseOffset = Mathf.Clamp(distance * 0.45f, 42f * scale, 300f * scale);
                float spreadFactor = totalSiblings > 1 ? Mathf.Lerp(0.5f, 1.5f, (float)siblingIndex / (totalSiblings - 1)) : 1.0f;
                float controlOffset = baseOffset * spreadFactor;

                Vector2 p0 = start;
                Vector2 p1 = new Vector2(start.x + controlOffset, start.y);
                Vector2 p2 = new Vector2(end.x - controlOffset, end.y);
                Vector2 p3 = end;

                canvas.DrawBezier(
                    dynamicEdgeColor,
                    Mathf.Max(1.25f, 2.1f * scale),
                    p0, p1, p2, p3);

                List<ShaderGraphEdge> allEdgesFromNode;
                if (nodeOutgoingEdges.TryGetValue(edge.OutputNode.ObjectId, out allEdgesFromNode) && allEdgesFromNode.Count > 1)
                {
                    int localIndex = allEdgesFromNode.IndexOf(edge);
                    string indexStr = (localIndex + 1).ToString(CultureInfo.InvariantCulture);
                    float fontSize = Mathf.Max(6.5f, 8.5f * scale);
                    Vector2 tStart = EvaluateBezier(p0, p1, p2, p3, 0.22f);
                    Vector2 tEnd = EvaluateBezier(p0, p1, p2, p3, 0.78f);
                    Color32 indexColor = GetIndexColor(localIndex);
                    
                    float radius = Mathf.Max(5f, 7f * scale);
                    canvas.FillEllipse(BackgroundColor, new Rect(tStart.x - radius, tStart.y - radius, radius * 2f, radius * 2f));
                    canvas.FillEllipse(BackgroundColor, new Rect(tEnd.x - radius, tEnd.y - radius, radius * 2f, radius * 2f));

                    float offsetX = (indexStr.Length * fontSize * 0.28f);
                    float offsetY = fontSize * 0.5f;

                    canvas.DrawText(indexStr, "Consolas", fontSize, true, indexColor, new Vector2(tStart.x - offsetX, tStart.y - offsetY));
                    canvas.DrawText(indexStr, "Consolas", fontSize, true, indexColor, new Vector2(tEnd.x - offsetX, tEnd.y - offsetY));
                }
            }

            for (int index = 0; index < layouts.Count; index++)
            {
                DrawNode(canvas, layouts[index], bounds, scale);
            }

            ShaderGraphCanvasNodeLayout vertexLayout = layouts.FirstOrDefault(l => l.Node.DisplayName.Equals("Vertex", StringComparison.OrdinalIgnoreCase));
            ShaderGraphCanvasNodeLayout fragmentLayout = layouts.FirstOrDefault(l => l.Node.DisplayName.Equals("Fragment", StringComparison.OrdinalIgnoreCase));
            if (vertexLayout != null && fragmentLayout != null)
            {
                Rect vRect = TransformRect(new Rect(vertexLayout.X, vertexLayout.Y, vertexLayout.Width, vertexLayout.Height), bounds, scale);
                Rect fRect = TransformRect(new Rect(fragmentLayout.X, fragmentLayout.Y, fragmentLayout.Width, fragmentLayout.Height), bounds, scale);
                
                float startX = vRect.center.x;
                float startY = vRect.yMax;
                float endX = fRect.center.x;
                float endY = fRect.yMin;

                Color32 lineColor = new Color32(110, 118, 132, 255);
                float lineWidth = Mathf.Max(1.25f, 2.1f * scale);
                canvas.DrawLine(lineColor, lineWidth, new Vector2(startX, startY), new Vector2(endX, endY));
                
                float radius = Mathf.Max(2.8f, 4f * scale);
                canvas.FillEllipse(NodeFillColor, new Rect(startX - radius, startY - radius, radius * 2f, radius * 2f));
                canvas.DrawEllipse(lineColor, lineWidth, new Rect(startX - radius, startY - radius, radius * 2f, radius * 2f));
                
                canvas.FillEllipse(NodeFillColor, new Rect(endX - radius, endY - radius, radius * 2f, radius * 2f));
                canvas.DrawEllipse(lineColor, lineWidth, new Rect(endX - radius, endY - radius, radius * 2f, radius * 2f));
            }

            canvas.Save(pngPath);
        }
    }

    private static void DrawBackground(SystemDrawingPngCanvas canvas, int width, int height, float scale)
    {
        canvas.Clear(BackgroundColor);

        float baseSpacing = Mathf.Max(16f, 32f * scale);
        int lineIndex = 0;
        for (float x = 0f; x <= width; x += baseSpacing)
        {
            canvas.DrawLine(lineIndex % 4 == 0 ? GridMajorColor : GridMinorColor, 1f, new Vector2(x, 0f), new Vector2(x, height));
            lineIndex++;
        }

        lineIndex = 0;
        for (float y = 0f; y <= height; y += baseSpacing)
        {
            canvas.DrawLine(lineIndex % 4 == 0 ? GridMajorColor : GridMinorColor, 1f, new Vector2(0f, y), new Vector2(width, y));
            lineIndex++;
        }
    }

    private static void DrawNode(SystemDrawingPngCanvas canvas, ShaderGraphCanvasNodeLayout layout, Rect bounds, float scale)
    {
        Rect rect = TransformRect(new Rect(layout.X, layout.Y, layout.Width, layout.Height), bounds, scale);
        float headerHeight = Mathf.Min(rect.height * 0.32f, 30f * scale);
        float badgeHeight = Mathf.Max(16f, 18f * scale);
        float badgeWidth = Mathf.Max(24f, 28f * scale);
        float padding = Mathf.Max(6f, 10f * scale);

        canvas.FillRectangle(NodeFillColor, rect);
        canvas.FillRectangle(NodeHeaderColor, new Rect(rect.x, rect.y, rect.width, headerHeight));
        canvas.DrawRectangle(NodeBorderColor, Mathf.Max(1f, 1.3f * scale), rect);

        Rect badgeRect = new Rect(rect.x + padding, rect.y + Mathf.Max(5f, 6f * scale), badgeWidth, badgeHeight);
        canvas.FillRectangle(BadgeFillColor, badgeRect);
        canvas.DrawText(
            layout.Node.Index.ToString(CultureInfo.InvariantCulture),
            "Consolas",
            Mathf.Max(8f, 9.5f * scale),
            true,
            TitleColor,
            new Vector2(badgeRect.x + 4f * scale, badgeRect.y + 2f * scale));

        float titleX = badgeRect.xMax + padding;
        float titleWidth = rect.xMax - titleX - padding;
        string titleText = FitText(layout.Node.DisplayName, titleWidth, Mathf.Max(8f, 11.5f * scale), 0.58f);

        canvas.DrawText(
            titleText,
            "Segoe UI",
            Mathf.Max(8f, 11.5f * scale),
            true,
            TitleColor,
            new Vector2(titleX, rect.y + headerHeight * 0.5f - Mathf.Max(4f, 5.5f * scale)));

        bool drawSlotText = scale >= 0.42f;
        for (int index = 0; index < layout.InputSlots.Count; index++)
        {
            ShaderGraphSlot slot = layout.InputSlots[index];
            Vector2 anchor = TransformPoint(layout.GetAnchor(slot.Id, ShaderGraphSlotDirection.Input), bounds, scale);
            float radius = Mathf.Max(2.8f, 4f * scale);
            Color32 slotColor = GetSlotColor(slot.TypeName);
            canvas.FillEllipse(NodeFillColor, new Rect(anchor.x - radius, anchor.y - radius, radius * 2f, radius * 2f));
            canvas.DrawEllipse(slotColor, Mathf.Max(1f, 1.4f * scale), new Rect(anchor.x - radius, anchor.y - radius, radius * 2f, radius * 2f));

            if (drawSlotText)
            {
                float availableWidth = rect.width * 0.48f - padding * 2f;
                canvas.DrawText(
                    FitText(slot.DisplayName, availableWidth, Mathf.Max(7f, 8.5f * scale), 0.54f),
                    "Segoe UI",
                    Mathf.Max(7f, 8.5f * scale),
                    false,
                    SecondaryTextColor,
                    new Vector2(anchor.x + radius + 5f * scale, anchor.y - 6f * scale));
            }
        }

        for (int index = 0; index < layout.OutputSlots.Count; index++)
        {
            ShaderGraphSlot slot = layout.OutputSlots[index];
            Vector2 anchor = TransformPoint(layout.GetAnchor(slot.Id, ShaderGraphSlotDirection.Output), bounds, scale);
            float radius = Mathf.Max(2.8f, 4f * scale);
            Color32 slotColor = GetSlotColor(slot.TypeName);
            canvas.FillEllipse(NodeFillColor, new Rect(anchor.x - radius, anchor.y - radius, radius * 2f, radius * 2f));
            canvas.DrawEllipse(slotColor, Mathf.Max(1f, 1.4f * scale), new Rect(anchor.x - radius, anchor.y - radius, radius * 2f, radius * 2f));

            if (drawSlotText)
            {
                float availableWidth = rect.width * 0.48f - padding * 2f;
                string slotText = FitText(slot.DisplayName, availableWidth, Mathf.Max(7f, 8.5f * scale), 0.54f);
                float textWidth = EstimateTextWidth(slotText, Mathf.Max(7f, 8.5f * scale), 0.54f);
                canvas.DrawText(
                    slotText,
                    "Segoe UI",
                    Mathf.Max(7f, 8.5f * scale),
                    false,
                    SecondaryTextColor,
                    new Vector2(anchor.x - radius - 5f * scale - textWidth, anchor.y - 6f * scale));
            }
        }
    }

    private static Rect CalculateBounds(List<ShaderGraphCanvasNodeLayout> layouts)
    {
        if (layouts.Count == 0)
        {
            return new Rect(0f, 0f, 960f, 540f);
        }

        float minX = layouts.Min(layout => layout.X);
        float minY = layouts.Min(layout => layout.Y);
        float maxX = layouts.Max(layout => layout.X + layout.Width);
        float maxY = layouts.Max(layout => layout.Y + layout.Height);
        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    private static Vector2 TransformPoint(Vector2 point, Rect bounds, float scale)
    {
        return new Vector2(
            (point.x - bounds.xMin + CanvasPadding) * scale,
            (point.y - bounds.yMin + CanvasPadding) * scale);
    }

    private static Rect TransformRect(Rect rect, Rect bounds, float scale)
    {
        return new Rect(
            (rect.x - bounds.xMin + CanvasPadding) * scale,
            (rect.y - bounds.yMin + CanvasPadding) * scale,
            rect.width * scale,
            rect.height * scale);
    }

    private static string FitText(string value, float maxWidth, float fontSize, float widthFactor)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (EstimateTextWidth(value, fontSize, widthFactor) <= maxWidth)
        {
            return value;
        }

        const string ellipsis = "...";
        for (int length = value.Length - 1; length > 0; length--)
        {
            string candidate = value.Substring(0, length) + ellipsis;
            if (EstimateTextWidth(candidate, fontSize, widthFactor) <= maxWidth)
            {
                return candidate;
            }
        }

        return ellipsis;
    }

    private static float EstimateTextWidth(string value, float fontSize, float widthFactor)
    {
        return (value ?? string.Empty).Length * fontSize * widthFactor;
    }
}

internal static class ShaderGraphLayoutBuilder
{
    internal static List<ShaderGraphCanvasNodeLayout> Build(ShaderGraphDocument document)
    {
        List<ShaderGraphCanvasNodeLayout> layouts = new List<ShaderGraphCanvasNodeLayout>();
        List<ShaderGraphNode> fallbackNodes = new List<ShaderGraphNode>();
        Dictionary<string, List<ShaderGraphEdge>> incomingEdges = BuildEdgeMap(document.Edges, true);
        Dictionary<string, List<ShaderGraphEdge>> outgoingEdges = BuildEdgeMap(document.Edges, false);

        for (int index = 0; index < document.Nodes.Count; index++)
        {
            ShaderGraphNode node = document.Nodes[index];
            bool isMasterNode = node.DisplayName.Equals("Vertex", StringComparison.OrdinalIgnoreCase) || node.DisplayName.Equals("Fragment", StringComparison.OrdinalIgnoreCase);
            
            if (HasExplicitRect(node) && !isMasterNode)
            {
                layouts.Add(ShaderGraphCanvasNodeLayout.Create(node, node.Position.x * 2f, node.Position.y * 2f, node.Position.width, node.Position.height));
            }
            else
            {
                fallbackNodes.Add(node);
            }
        }

        if (fallbackNodes.Count > 0)
        {
            float maxRight = layouts.Count > 0 ? layouts.Max(layout => layout.X + layout.Width) : 640f;
            float minTop = layouts.Count > 0 ? layouts.Min(layout => layout.Y) : 0f;
            float maxBottom = layouts.Count > 0 ? layouts.Max(layout => layout.Y + layout.Height) : 540f;
            float middleY = (minTop + maxBottom) * 0.5f;
            float fallbackX = maxRight + 260f;

            List<ShaderGraphCanvasNodeLayout> masterLayouts = new List<ShaderGraphCanvasNodeLayout>();

            foreach (ShaderGraphNode node in fallbackNodes.OrderBy(n => GetFallbackCategoryOrder(n.DisplayName)))
            {
                ShaderGraphCanvasNodeLayout layout = ShaderGraphCanvasNodeLayout.Create(node, fallbackX, 0f, 0f, 0f);
                masterLayouts.Add(layout);
            }

            float totalHeight = masterLayouts.Sum(l => l.Height) + (masterLayouts.Count - 1) * 28f;
            float currentY = middleY - totalHeight * 0.5f;

            foreach (ShaderGraphCanvasNodeLayout layout in masterLayouts)
            {
                layout.Y = currentY;
                layouts.Add(layout);
                currentY += layout.Height + 28f;
            }
        }

        RemoveOverlaps(layouts);
        return layouts.OrderBy(layout => layout.X).ThenBy(layout => layout.Y).ToList();
    }

    private static void RemoveOverlaps(List<ShaderGraphCanvasNodeLayout> layouts)
    {
        float paddingX = 40f;
        float paddingY = 40f;
        bool moved = true;
        int iterations = 0;
        
        while (moved && iterations < 500)
        {
            moved = false;
            iterations++;
            
            for (int i = 0; i < layouts.Count; i++)
            {
                for (int j = i + 1; j < layouts.Count; j++)
                {
                    ShaderGraphCanvasNodeLayout a = layouts[i];
                    ShaderGraphCanvasNodeLayout b = layouts[j];

                    float aRight = a.X + a.Width + paddingX;
                    float aBottom = a.Y + a.Height + paddingY;
                    float bRight = b.X + b.Width + paddingX;
                    float bBottom = b.Y + b.Height + paddingY;

                    if (a.X < bRight && aRight > b.X && a.Y < bBottom && aBottom > b.Y)
                    {
                        moved = true;
                        
                        float overlapX = Mathf.Min(aRight - b.X, bRight - a.X);
                        float overlapY = Mathf.Min(aBottom - b.Y, bBottom - a.Y);

                        if (overlapX < overlapY)
                        {
                            float shift = overlapX / 2f + 0.1f;
                            if (a.X < b.X)
                            {
                                a.X -= shift;
                                b.X += shift;
                            }
                            else
                            {
                                a.X += shift;
                                b.X -= shift;
                            }
                        }
                        else
                        {
                            float shift = overlapY / 2f + 0.1f;
                            if (a.Y < b.Y)
                            {
                                a.Y -= shift;
                                b.Y += shift;
                            }
                            else
                            {
                                a.Y += shift;
                                b.Y -= shift;
                            }
                        }
                    }
                }
            }
        }
    }

    private static bool HasExplicitRect(ShaderGraphNode node)
    {
        return node.Position.width > 1f || node.Position.height > 1f || node.Position.x != 0f || node.Position.y != 0f;
    }

    private static Dictionary<string, List<ShaderGraphEdge>> BuildEdgeMap(List<ShaderGraphEdge> edges, bool incoming)
    {
        Dictionary<string, List<ShaderGraphEdge>> edgeMap = new Dictionary<string, List<ShaderGraphEdge>>(StringComparer.OrdinalIgnoreCase);
        foreach (ShaderGraphEdge edge in edges)
        {
            string key = incoming ? edge.InputNodeId : edge.OutputNodeId;
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            List<ShaderGraphEdge> list;
            if (!edgeMap.TryGetValue(key, out list))
            {
                list = new List<ShaderGraphEdge>();
                edgeMap[key] = list;
            }

            list.Add(edge);
        }

        return edgeMap;
    }

    private static float EstimateFallbackY(
        ShaderGraphNode node,
        Dictionary<string, List<ShaderGraphEdge>> incomingEdges,
        Dictionary<string, List<ShaderGraphEdge>> outgoingEdges)
    {
        List<float> samples = new List<float>();

        List<ShaderGraphEdge> incoming;
        if (incomingEdges.TryGetValue(node.ObjectId, out incoming))
        {
            for (int index = 0; index < incoming.Count; index++)
            {
                ShaderGraphNode sourceNode = incoming[index].OutputNode;
                if (sourceNode == null || sourceNode.Position.height <= 1f)
                {
                    continue;
                }

                samples.Add(sourceNode.Position.y + sourceNode.Position.height * 0.5f);
            }
        }

        List<ShaderGraphEdge> outgoing;
        if (outgoingEdges.TryGetValue(node.ObjectId, out outgoing))
        {
            for (int index = 0; index < outgoing.Count; index++)
            {
                ShaderGraphNode targetNode = outgoing[index].InputNode;
                if (targetNode == null || targetNode.Position.height <= 1f)
                {
                    continue;
                }

                samples.Add(targetNode.Position.y + targetNode.Position.height * 0.5f);
            }
        }

        if (samples.Count > 0)
        {
            return samples.Average() - 40f;
        }

        if (node.DisplayName.Equals("Vertex", StringComparison.OrdinalIgnoreCase) || node.DisplayName.StartsWith("VertexDescription", StringComparison.OrdinalIgnoreCase))
        {
            return 80f + node.Index * 54f;
        }

        if (node.DisplayName.Equals("Fragment", StringComparison.OrdinalIgnoreCase) || node.DisplayName.StartsWith("SurfaceDescription", StringComparison.OrdinalIgnoreCase))
        {
            return 420f + node.Index * 54f;
        }

        return 180f + node.Index * 72f;
    }

    private static int GetFallbackCategoryOrder(string displayName)
    {
        if (displayName.Equals("Vertex", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("VertexDescription", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (displayName.Equals("Fragment", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("SurfaceDescription", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return 2;
    }
}

internal static class ShaderGraphSvgWriter
{
    private const float CanvasPadding = 48f;

    private static Color32 GetIndexColor(int index)
    {
        Color32[] colors = new Color32[]
        {
            new Color32(239, 68, 68, 255),   // Red
            new Color32(34, 197, 94, 255),   // Green
            new Color32(59, 130, 246, 255),  // Blue
            new Color32(234, 179, 8, 255),   // Yellow
            new Color32(168, 85, 247, 255),  // Purple
            new Color32(236, 72, 153, 255),  // Pink
            new Color32(20, 184, 166, 255),  // Teal
            new Color32(249, 115, 22, 255),  // Orange
        };
        return colors[index % colors.Length];
    }

    private static string ToHex(Color32 color)
    {
        return string.Format("#{0:X2}{1:X2}{2:X2}", color.r, color.g, color.b);
    }

    private static Color32 GetSlotColor(string typeName)
    {
        if (string.IsNullOrEmpty(typeName)) return new Color32(132, 228, 231, 255);
        if (typeName.IndexOf("Vector1", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Float", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("1", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(132, 228, 231, 255);
        if (typeName.IndexOf("Vector2", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("UV", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("2", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(154, 239, 146, 255);
        if (typeName.IndexOf("Vector3", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("3", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(243, 239, 131, 255);
        if (typeName.IndexOf("Vector4", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Color", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("4", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(255, 139, 139, 255);
        if (typeName.IndexOf("Texture2D", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Texture", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(255, 139, 139, 255);
        if (typeName.IndexOf("Boolean", StringComparison.OrdinalIgnoreCase) >= 0) return new Color32(194, 139, 255, 255);
        return new Color32(132, 228, 231, 255);
    }

    private static Vector2 EvaluateBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float u = 1f - t;
        float tt = t * t;
        float uu = u * u;
        float uuu = uu * u;
        float ttt = tt * t;
        Vector2 p = uuu * p0;
        p += 3f * uu * t * p1;
        p += 3f * u * tt * p2;
        p += ttt * p3;
        return p;
    }

    internal static void Write(ShaderGraphDocument document, string svgPath)
    {
        List<ShaderGraphCanvasNodeLayout> layouts = ShaderGraphLayoutBuilder.Build(document);
        Rect bounds = CalculateBounds(layouts);
        float logicalWidth = Mathf.Max(640f, bounds.width + CanvasPadding * 2f);
        float logicalHeight = Mathf.Max(360f, bounds.height + CanvasPadding * 2f);

        StringBuilder svg = new StringBuilder();
        svg.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0}\" height=\"{1}\" viewBox=\"0 0 {0} {1}\">", logicalWidth, logicalHeight));
        svg.AppendLine("<style>");
        svg.AppendLine("  text { font-family: 'Segoe UI', Arial, sans-serif; }");
        svg.AppendLine("  .node-type { font-family: 'Consolas', monospace; }");
        svg.AppendLine("</style>");
        
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<rect width=\"{0}\" height=\"{1}\" fill=\"#1C1E22\" />", logicalWidth, logicalHeight));

        float baseSpacing = 32f;
        svg.AppendLine("<g stroke-width=\"1\">");
        int lineIndex = 0;
        for (float x = 0f; x <= logicalWidth; x += baseSpacing)
        {
            string col = lineIndex % 4 == 0 ? "#32363D" : "#26292E";
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<line x1=\"{0}\" y1=\"0\" x2=\"{0}\" y2=\"{1}\" stroke=\"{2}\" />", x, logicalHeight, col));
            lineIndex++;
        }
        lineIndex = 0;
        for (float y = 0f; y <= logicalHeight; y += baseSpacing)
        {
            string col = lineIndex % 4 == 0 ? "#32363D" : "#26292E";
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<line x1=\"0\" y1=\"{0}\" x2=\"{1}\" y2=\"{0}\" stroke=\"{2}\" />", y, logicalWidth, col));
            lineIndex++;
        }
        svg.AppendLine("</g>");

        Dictionary<string, ShaderGraphCanvasNodeLayout> layoutMap = layouts.ToDictionary(layout => layout.Node.ObjectId, StringComparer.OrdinalIgnoreCase);

        var outgoingGroup = document.Edges
            .Where(e => e.OutputNode != null && e.InputNode != null && layoutMap.ContainsKey(e.OutputNode.ObjectId) && layoutMap.ContainsKey(e.InputNode.ObjectId))
            .GroupBy(e => e.OutputNode.ObjectId + "_" + e.OutputSlotId)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => layoutMap[e.InputNode.ObjectId].GetAnchor(e.InputSlotId, ShaderGraphSlotDirection.Input).y).ToList());

        var nodeOutgoingEdges = document.Edges
            .Where(e => e.OutputNode != null && e.InputNode != null && layoutMap.ContainsKey(e.OutputNode.ObjectId) && layoutMap.ContainsKey(e.InputNode.ObjectId))
            .GroupBy(e => e.OutputNode.ObjectId)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => layoutMap[e.OutputNode.ObjectId].GetAnchor(e.OutputSlotId, ShaderGraphSlotDirection.Output).y)
                                            .ThenBy(e => layoutMap[e.InputNode.ObjectId].GetAnchor(e.InputSlotId, ShaderGraphSlotDirection.Input).y).ToList());

        svg.AppendLine("<g fill=\"none\">");
        foreach (ShaderGraphEdge edge in document.Edges)
        {
            ShaderGraphCanvasNodeLayout outputLayout;
            ShaderGraphCanvasNodeLayout inputLayout;
            if (edge.OutputNode == null || edge.InputNode == null || !layoutMap.TryGetValue(edge.OutputNode.ObjectId, out outputLayout) || !layoutMap.TryGetValue(edge.InputNode.ObjectId, out inputLayout))
                continue;

            ShaderGraphSlot outputSlot = outputLayout.OutputSlots.FirstOrDefault(s => s.Id == edge.OutputSlotId);
            Color32 edgeColor = outputSlot != null ? GetSlotColor(outputSlot.TypeName) : new Color32(68, 192, 255, 255);

            Vector2 start = TransformPoint(outputLayout.GetAnchor(edge.OutputSlotId, ShaderGraphSlotDirection.Output), bounds);
            Vector2 end = TransformPoint(inputLayout.GetAnchor(edge.InputSlotId, ShaderGraphSlotDirection.Input), bounds);
            
            string groupKey = edge.OutputNode.ObjectId + "_" + edge.OutputSlotId;
            int siblingIndex = 0;
            int totalSiblings = 1;
            List<ShaderGraphEdge> siblings;
            if (outgoingGroup.TryGetValue(groupKey, out siblings))
            {
                siblingIndex = siblings.IndexOf(edge);
                totalSiblings = siblings.Count;
            }

            float distance = Vector2.Distance(start, end);
            float baseOffset = Mathf.Clamp(distance * 0.45f, 42f, 300f);
            float spreadFactor = totalSiblings > 1 ? Mathf.Lerp(0.5f, 1.5f, (float)siblingIndex / (totalSiblings - 1)) : 1.0f;
            float controlOffset = baseOffset * spreadFactor;

            Vector2 p0 = start;
            Vector2 p1 = new Vector2(start.x + controlOffset, start.y);
            Vector2 p2 = new Vector2(end.x - controlOffset, end.y);
            Vector2 p3 = end;

            svg.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "<path d=\"M {0},{1} C {2},{3} {4},{5} {6},{7}\" stroke=\"{8}\" stroke-width=\"2.1\" />",
                p0.x, p0.y, p1.x, p1.y, p2.x, p2.y, p3.x, p3.y, ToHex(edgeColor)));

            List<ShaderGraphEdge> allEdgesFromNode;
            if (nodeOutgoingEdges.TryGetValue(edge.OutputNode.ObjectId, out allEdgesFromNode) && allEdgesFromNode.Count > 1)
            {
                int localIndex = allEdgesFromNode.IndexOf(edge);
                string indexStr = (localIndex + 1).ToString(CultureInfo.InvariantCulture);
                Vector2 tStart = EvaluateBezier(p0, p1, p2, p3, 0.22f);
                Vector2 tEnd = EvaluateBezier(p0, p1, p2, p3, 0.78f);
                Color32 indexColor = GetIndexColor(localIndex);
                string hexColor = ToHex(indexColor);
                
                svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<circle cx=\"{0}\" cy=\"{1}\" r=\"7\" fill=\"#1C1E22\" stroke=\"none\" />", tStart.x, tStart.y));
                svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<circle cx=\"{0}\" cy=\"{1}\" r=\"7\" fill=\"#1C1E22\" stroke=\"none\" />", tEnd.x, tEnd.y));

                svg.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "<text x=\"{0}\" y=\"{1}\" fill=\"{3}\" font-size=\"9\" font-family=\"Consolas\" font-weight=\"bold\" text-anchor=\"middle\" dominant-baseline=\"central\" stroke=\"none\">{2}</text>",
                    tStart.x, tStart.y, indexStr, hexColor));
                svg.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "<text x=\"{0}\" y=\"{1}\" fill=\"{3}\" font-size=\"9\" font-family=\"Consolas\" font-weight=\"bold\" text-anchor=\"middle\" dominant-baseline=\"central\" stroke=\"none\">{2}</text>",
                    tEnd.x, tEnd.y, indexStr, hexColor));
            }
        }

        ShaderGraphCanvasNodeLayout vertexLayout = layouts.FirstOrDefault(l => l.Node.DisplayName.Equals("Vertex", StringComparison.OrdinalIgnoreCase));
        ShaderGraphCanvasNodeLayout fragmentLayout = layouts.FirstOrDefault(l => l.Node.DisplayName.Equals("Fragment", StringComparison.OrdinalIgnoreCase));
        if (vertexLayout != null && fragmentLayout != null)
        {
            Rect vRect = TransformRect(new Rect(vertexLayout.X, vertexLayout.Y, vertexLayout.Width, vertexLayout.Height), bounds);
            Rect fRect = TransformRect(new Rect(fragmentLayout.X, fragmentLayout.Y, fragmentLayout.Width, fragmentLayout.Height), bounds);
            float startX = vRect.center.x, startY = vRect.yMax, endX = fRect.center.x, endY = fRect.yMin;
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<line x1=\"{0}\" y1=\"{1}\" x2=\"{2}\" y2=\"{3}\" stroke=\"#6E7684\" stroke-width=\"2.1\" />", startX, startY, endX, endY));
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<circle cx=\"{0}\" cy=\"{1}\" r=\"4\" fill=\"#2B2E34\" stroke=\"#6E7684\" stroke-width=\"1.4\" />", startX, startY));
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<circle cx=\"{0}\" cy=\"{1}\" r=\"4\" fill=\"#2B2E34\" stroke=\"#6E7684\" stroke-width=\"1.4\" />", endX, endY));
        }
        svg.AppendLine("</g>");

        foreach (ShaderGraphCanvasNodeLayout layout in layouts)
        {
            DrawNode(svg, layout, bounds);
        }

        svg.AppendLine("</svg>");
        File.WriteAllText(svgPath, svg.ToString(), new UTF8Encoding(false));
    }

    private static void DrawNode(StringBuilder svg, ShaderGraphCanvasNodeLayout layout, Rect bounds)
    {
        Rect rect = TransformRect(new Rect(layout.X, layout.Y, layout.Width, layout.Height), bounds);
        float headerHeight = Mathf.Min(rect.height * 0.32f, 30f);
        float badgeHeight = 18f, badgeWidth = 28f, padding = 10f;

        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<rect x=\"{0}\" y=\"{1}\" width=\"{2}\" height=\"{3}\" fill=\"#2B2E34\" stroke=\"#6E7684\" stroke-width=\"1.3\" rx=\"4\" />", rect.x, rect.y, rect.width, rect.height));
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<path d=\"M {0},{4} Q {0},{1} {2},{1} L {3},{1} Q {5},{1} {5},{4} L {5},{6} L {0},{6} Z\" fill=\"#3E444F\" />", 
            rect.x, rect.y, rect.x + 4, rect.xMax - 4, rect.y + 4, rect.xMax, rect.y + headerHeight));

        float badgeY = rect.y + 6f;
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<rect x=\"{0}\" y=\"{1}\" width=\"{2}\" height=\"{3}\" fill=\"#0EA5E9\" rx=\"2\" />", rect.x + padding, badgeY, badgeWidth, badgeHeight));
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<text x=\"{0}\" y=\"{1}\" fill=\"#F1F5F9\" font-size=\"9.5\" font-family=\"Consolas\" font-weight=\"bold\">{2}</text>", rect.x + padding + 4f, badgeY + 12f, layout.Node.Index));

        float titleX = rect.x + padding + badgeWidth + padding;
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<text x=\"{0}\" y=\"{1}\" fill=\"#F1F5F9\" font-size=\"11.5\" font-weight=\"bold\">{2}</text>", titleX, rect.y + headerHeight * 0.5f + 4f, EscapeXml(layout.Node.DisplayName)));

        foreach (ShaderGraphSlot slot in layout.InputSlots)
        {
            Vector2 anchor = TransformPoint(layout.GetAnchor(slot.Id, ShaderGraphSlotDirection.Input), bounds);
            Color32 color = GetSlotColor(slot.TypeName);
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<circle cx=\"{0}\" cy=\"{1}\" r=\"4\" fill=\"#2B2E34\" stroke=\"{2}\" stroke-width=\"1.4\" />", anchor.x, anchor.y, ToHex(color)));
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<text x=\"{0}\" y=\"{1}\" fill=\"#A6AFBD\" font-size=\"8.5\">{2}</text>", anchor.x + 9f, anchor.y + 3f, EscapeXml(slot.DisplayName)));
        }

        foreach (ShaderGraphSlot slot in layout.OutputSlots)
        {
            Vector2 anchor = TransformPoint(layout.GetAnchor(slot.Id, ShaderGraphSlotDirection.Output), bounds);
            Color32 color = GetSlotColor(slot.TypeName);
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<circle cx=\"{0}\" cy=\"{1}\" r=\"4\" fill=\"#2B2E34\" stroke=\"{2}\" stroke-width=\"1.4\" />", anchor.x, anchor.y, ToHex(color)));
            svg.AppendLine(string.Format(CultureInfo.InvariantCulture, "<text x=\"{0}\" y=\"{1}\" fill=\"#A6AFBD\" font-size=\"8.5\" text-anchor=\"end\">{2}</text>", anchor.x - 9f, anchor.y + 3f, EscapeXml(slot.DisplayName)));
        }
    }

    private static Rect CalculateBounds(List<ShaderGraphCanvasNodeLayout> layouts)
    {
        if (layouts.Count == 0) return new Rect(0f, 0f, 960f, 540f);
        float minX = layouts.Min(l => l.X), minY = layouts.Min(l => l.Y);
        float maxX = layouts.Max(l => l.X + l.Width), maxY = layouts.Max(l => l.Y + l.Height);
        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    private static Vector2 TransformPoint(Vector2 point, Rect bounds)
    {
        return new Vector2(point.x - bounds.xMin + CanvasPadding, point.y - bounds.yMin + CanvasPadding);
    }

    private static Rect TransformRect(Rect rect, Rect bounds)
    {
        return new Rect(rect.x - bounds.xMin + CanvasPadding, rect.y - bounds.yMin + CanvasPadding, rect.width, rect.height);
    }

    private static string EscapeXml(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");
    }
}

internal sealed class SystemDrawingPngCanvas : IDisposable
{
    private readonly Type colorType;
    private readonly Type bitmapType;
    private readonly Type graphicsType;
    private readonly Type imageType;
    private readonly Type penType;
    private readonly Type brushType;
    private readonly Type solidBrushType;
    private readonly Type fontType;
    private readonly Type imageFormatType;

    private readonly object bitmap;
    private readonly object graphics;
    private readonly object pngImageFormat;
    private readonly Dictionary<string, object> penCache = new Dictionary<string, object>();
    private readonly Dictionary<string, object> brushCache = new Dictionary<string, object>();
    private readonly Dictionary<string, object> fontCache = new Dictionary<string, object>();

    private SystemDrawingPngCanvas(int width, int height)
    {
        colorType = ResolveTypeOrThrow("System.Drawing.Color");
        bitmapType = ResolveTypeOrThrow("System.Drawing.Bitmap");
        graphicsType = ResolveTypeOrThrow("System.Drawing.Graphics");
        imageType = ResolveTypeOrThrow("System.Drawing.Image");
        penType = ResolveTypeOrThrow("System.Drawing.Pen");
        brushType = ResolveTypeOrThrow("System.Drawing.Brush");
        solidBrushType = ResolveTypeOrThrow("System.Drawing.SolidBrush");
        fontType = ResolveTypeOrThrow("System.Drawing.Font");
        imageFormatType = ResolveTypeOrThrow("System.Drawing.Imaging.ImageFormat");

        bitmap = Activator.CreateInstance(bitmapType, width, height);
        graphics = graphicsType.GetMethod("FromImage", BindingFlags.Public | BindingFlags.Static, null, new[] { imageType }, null)
            .Invoke(null, new[] { bitmap });
        pngImageFormat = imageFormatType.GetProperty("Png", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);

        SetEnumProperty(graphics, graphicsType, "SmoothingMode", "System.Drawing.Drawing2D.SmoothingMode", "AntiAlias");
        SetEnumProperty(graphics, graphicsType, "CompositingQuality", "System.Drawing.Drawing2D.CompositingQuality", "HighQuality");
        SetEnumProperty(graphics, graphicsType, "TextRenderingHint", "System.Drawing.Text.TextRenderingHint", "AntiAliasGridFit");
    }

    internal static SystemDrawingPngCanvas Create(int width, int height)
    {
        return new SystemDrawingPngCanvas(width, height);
    }

    internal void Clear(Color32 color)
    {
        graphicsType.GetMethod("Clear", new[] { colorType }).Invoke(graphics, new[] { CreateColor(color) });
    }

    internal void DrawLine(Color32 color, float width, Vector2 from, Vector2 to)
    {
        object pen = GetPen(color, width);
        graphicsType.GetMethod("DrawLine", new[] { penType, typeof(float), typeof(float), typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { pen, from.x, from.y, to.x, to.y });
    }

    internal void DrawBezier(Color32 color, float width, Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
    {
        object pen = GetPen(color, width);
        graphicsType.GetMethod(
                "DrawBezier",
                new[] { penType, typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { pen, p1.x, p1.y, p2.x, p2.y, p3.x, p3.y, p4.x, p4.y });
    }

    internal void FillRectangle(Color32 color, Rect rect)
    {
        object brush = GetBrush(color);
        graphicsType.GetMethod("FillRectangle", new[] { brushType, typeof(float), typeof(float), typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { brush, rect.x, rect.y, rect.width, rect.height });
    }

    internal void DrawRectangle(Color32 color, float width, Rect rect)
    {
        object pen = GetPen(color, width);
        graphicsType.GetMethod("DrawRectangle", new[] { penType, typeof(float), typeof(float), typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { pen, rect.x, rect.y, rect.width, rect.height });
    }

    internal void FillEllipse(Color32 color, Rect rect)
    {
        object brush = GetBrush(color);
        graphicsType.GetMethod("FillEllipse", new[] { brushType, typeof(float), typeof(float), typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { brush, rect.x, rect.y, rect.width, rect.height });
    }

    internal void DrawEllipse(Color32 color, float width, Rect rect)
    {
        object pen = GetPen(color, width);
        graphicsType.GetMethod("DrawEllipse", new[] { penType, typeof(float), typeof(float), typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { pen, rect.x, rect.y, rect.width, rect.height });
    }

    internal void DrawText(string text, string fontFamily, float fontSize, bool bold, Color32 color, Vector2 position)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        object font = GetFont(fontFamily, fontSize, bold);
        object brush = GetBrush(color);
        graphicsType.GetMethod("DrawString", new[] { typeof(string), fontType, brushType, typeof(float), typeof(float) })
            .Invoke(graphics, new object[] { text, font, brush, position.x, position.y });
    }

    internal void Save(string pngPath)
    {
        bitmapType.GetMethod("Save", new[] { typeof(string), imageFormatType }).Invoke(bitmap, new[] { pngPath, pngImageFormat });
    }

    public void Dispose()
    {
        foreach (KeyValuePair<string, object> pair in fontCache)
        {
            DisposeObject(pair.Value);
        }

        foreach (KeyValuePair<string, object> pair in penCache)
        {
            DisposeObject(pair.Value);
        }

        foreach (KeyValuePair<string, object> pair in brushCache)
        {
            DisposeObject(pair.Value);
        }

        DisposeObject(graphics);
        DisposeObject(bitmap);
    }

    private object GetPen(Color32 color, float width)
    {
        string key = color.r + "_" + color.g + "_" + color.b + "_" + color.a + "_" + width.ToString("0.###", CultureInfo.InvariantCulture);
        object pen;
        if (penCache.TryGetValue(key, out pen))
        {
            return pen;
        }

        pen = Activator.CreateInstance(penType, CreateColor(color), width);
        penCache[key] = pen;
        return pen;
    }

    private object GetBrush(Color32 color)
    {
        string key = color.r + "_" + color.g + "_" + color.b + "_" + color.a;
        object brush;
        if (brushCache.TryGetValue(key, out brush))
        {
            return brush;
        }

        brush = Activator.CreateInstance(solidBrushType, CreateColor(color));
        brushCache[key] = brush;
        return brush;
    }

    private object GetFont(string fontFamily, float size, bool bold)
    {
        string key = fontFamily + "_" + size.ToString("0.###", CultureInfo.InvariantCulture) + "_" + bold;
        object font;
        if (fontCache.TryGetValue(key, out font))
        {
            return font;
        }

        Type fontStyleType = ResolveTypeOrThrow("System.Drawing.FontStyle");
        object style = Enum.Parse(fontStyleType, bold ? "Bold" : "Regular");
        ConstructorInfo constructor = fontType.GetConstructor(new[] { typeof(string), typeof(float), fontStyleType });
        font = constructor != null
            ? constructor.Invoke(new object[] { fontFamily, size, style })
            : Activator.CreateInstance(fontType, fontFamily, size);
        fontCache[key] = font;
        return font;
    }

    private object CreateColor(Color32 color)
    {
        return colorType.GetMethod("FromArgb", new[] { typeof(int), typeof(int), typeof(int), typeof(int) })
            .Invoke(null, new object[] { (int)color.a, (int)color.r, (int)color.g, (int)color.b });
    }

    private static void SetEnumProperty(object instance, Type instanceType, string propertyName, string enumTypeName, string enumValue)
    {
        Type enumType = ResolveType(enumTypeName);
        PropertyInfo property = instanceType.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (enumType == null || property == null || !property.CanWrite)
        {
            return;
        }

        object value = Enum.Parse(enumType, enumValue);
        property.SetValue(instance, value, null);
    }

    private static Type ResolveTypeOrThrow(string fullName)
    {
        Type type = ResolveType(fullName);
        if (type == null)
        {
            throw new InvalidOperationException("PNG 导出依赖 Windows Editor 下的 System.Drawing/GDI+，当前环境未找到：" + fullName);
        }

        return type;
    }

    private static Type ResolveType(string fullName)
    {
        Assembly[] loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int index = 0; index < loadedAssemblies.Length; index++)
        {
            Type type = loadedAssemblies[index].GetType(fullName, false);
            if (type != null)
            {
                return type;
            }
        }

        string[] assemblyNames = { "System.Drawing", "System.Drawing.Common" };
        for (int index = 0; index < assemblyNames.Length; index++)
        {
            try
            {
                Assembly assembly = Assembly.Load(assemblyNames[index]);
                Type type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }
            catch
            {
            }
        }

        return Type.GetType(fullName, false);
    }

    private static void DisposeObject(object value)
    {
        IDisposable disposable = value as IDisposable;
        if (disposable != null)
        {
            disposable.Dispose();
        }
    }
}

internal sealed class ShaderGraphFallbackPlacement
{
    internal ShaderGraphFallbackPlacement(ShaderGraphNode node, float targetY, int categoryOrder, int fallbackIndex)
    {
        Node = node;
        TargetY = targetY;
        CategoryOrder = categoryOrder;
        FallbackIndex = fallbackIndex;
    }

    internal ShaderGraphNode Node { get; private set; }
    internal float TargetY { get; private set; }
    internal int CategoryOrder { get; private set; }
    internal int FallbackIndex { get; private set; }
}

internal sealed class ShaderGraphDocument
{
    internal ShaderGraphDocument(
        string graphName,
        string assetPath,
        int shaderGraphVersion,
        List<ShaderGraphNode> nodes,
        List<ShaderGraphEdge> edges,
        List<ShaderGraphNamedReference> properties)
    {
        GraphName = graphName;
        AssetPath = assetPath;
        ShaderGraphVersion = shaderGraphVersion;
        Nodes = nodes;
        Edges = edges;
        Properties = properties;
    }

    internal string GraphName { get; private set; }
    internal string AssetPath { get; private set; }
    internal int ShaderGraphVersion { get; private set; }
    internal List<ShaderGraphNode> Nodes { get; private set; }
    internal List<ShaderGraphEdge> Edges { get; private set; }
    internal List<ShaderGraphNamedReference> Properties { get; private set; }
}

internal sealed class ShaderGraphNode
{
    private readonly Dictionary<int, ShaderGraphSlot> slotMap;

    internal ShaderGraphNode(string objectId, string displayName, string typeName, Rect position, List<ShaderGraphSlot> slots)
    {
        ObjectId = objectId;
        DisplayName = displayName;
        TypeName = typeName;
        Position = position;
        Slots = slots;
        slotMap = slots.ToDictionary(slot => slot.Id);
    }

    internal int Index { get; set; }
    internal string GraphId { get; set; }
    internal string ObjectId { get; private set; }
    internal string DisplayName { get; private set; }
    internal string TypeName { get; private set; }
    internal Rect Position { get; private set; }
    internal List<ShaderGraphSlot> Slots { get; private set; }

    internal ShaderGraphSlot FindSlot(int slotId)
    {
        ShaderGraphSlot slot;
        return slotMap.TryGetValue(slotId, out slot) ? slot : null;
    }
}

internal sealed class ShaderGraphSlot
{
    internal ShaderGraphSlot(string objectId, int id, string displayName, string typeName, ShaderGraphSlotDirection direction, int visualIndex)
    {
        ObjectId = objectId;
        Id = id;
        DisplayName = displayName;
        TypeName = typeName;
        Direction = direction;
        VisualIndex = visualIndex;
    }

    internal string ObjectId { get; private set; }
    internal int Id { get; private set; }
    internal string DisplayName { get; private set; }
    internal string TypeName { get; private set; }
    internal ShaderGraphSlotDirection Direction { get; private set; }
    internal int VisualIndex { get; private set; }
}

internal sealed class ShaderGraphEdge
{
    internal ShaderGraphEdge(
        int index,
        ShaderGraphNode outputNode,
        ShaderGraphNode inputNode,
        string outputNodeId,
        string inputNodeId,
        int outputSlotId,
        int inputSlotId,
        string outputSlotName,
        string inputSlotName)
    {
        Index = index;
        OutputNode = outputNode;
        InputNode = inputNode;
        OutputNodeId = outputNodeId;
        InputNodeId = inputNodeId;
        OutputSlotId = outputSlotId;
        InputSlotId = inputSlotId;
        OutputSlotName = outputSlotName;
        InputSlotName = inputSlotName;
    }

    internal int Index { get; private set; }
    internal ShaderGraphNode OutputNode { get; private set; }
    internal ShaderGraphNode InputNode { get; private set; }
    internal string OutputNodeId { get; private set; }
    internal string InputNodeId { get; private set; }
    internal int OutputSlotId { get; private set; }
    internal int InputSlotId { get; private set; }
    internal string OutputSlotName { get; private set; }
    internal string InputSlotName { get; private set; }
}

internal sealed class ShaderGraphNamedReference
{
    internal ShaderGraphNamedReference(string objectId, string name, string typeName, string referenceName, string guid)
    {
        ObjectId = objectId;
        Name = name;
        TypeName = typeName;
        ReferenceName = referenceName;
        Guid = guid;
    }

    internal string ObjectId { get; private set; }
    internal string Name { get; private set; }
    internal string TypeName { get; private set; }
    internal string ReferenceName { get; private set; }
    internal string Guid { get; private set; }
}

internal sealed class ShaderGraphExportResult
{
    internal ShaderGraphExportResult(List<string> filePaths, bool shouldRefreshAssetDatabase)
    {
        FilePaths = filePaths;
        ShouldRefreshAssetDatabase = shouldRefreshAssetDatabase;
    }

    internal List<string> FilePaths { get; private set; }
    internal bool ShouldRefreshAssetDatabase { get; private set; }
}

internal sealed class ShaderGraphCanvasNodeLayout
{
    private const float HeaderHeight = 32f;
    private const float TypeLineHeight = 18f;
    private const float SlotTopPadding = HeaderHeight + TypeLineHeight;
    private const float SlotBottomPadding = 14f;
    private const float MinWidth = 180f;

    private readonly Dictionary<int, int> inputIndexMap = new Dictionary<int, int>();
    private readonly Dictionary<int, int> outputIndexMap = new Dictionary<int, int>();

    private ShaderGraphCanvasNodeLayout(ShaderGraphNode node, float x, float y, float width, float height, List<ShaderGraphSlot> inputSlots, List<ShaderGraphSlot> outputSlots)
    {
        Node = node;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        InputSlots = inputSlots;
        OutputSlots = outputSlots;
        BuildIndexMaps();
    }

    internal ShaderGraphNode Node { get; private set; }
    internal float X { get; set; }
    internal float Y { get; set; }
    internal float Width { get; private set; }
    internal float Height { get; private set; }
    internal List<ShaderGraphSlot> InputSlots { get; private set; }
    internal List<ShaderGraphSlot> OutputSlots { get; private set; }

    internal static ShaderGraphCanvasNodeLayout Create(ShaderGraphNode node, float x, float y, float width, float height)
    {
        List<ShaderGraphSlot> inputSlots = node.Slots
            .Where(slot => slot.Direction == ShaderGraphSlotDirection.Input)
            .OrderBy(slot => slot.VisualIndex)
            .ToList();
        List<ShaderGraphSlot> outputSlots = node.Slots
            .Where(slot => slot.Direction == ShaderGraphSlotDirection.Output)
            .OrderBy(slot => slot.VisualIndex)
            .ToList();

        int rowCount = Mathf.Max(1, Mathf.Max(inputSlots.Count, outputSlots.Count));

        int inputLabelLength = inputSlots.Count > 0 ? inputSlots.Max(slot => slot.DisplayName.Length) : 0;
        int outputLabelLength = outputSlots.Count > 0 ? outputSlots.Max(slot => slot.DisplayName.Length) : 0;
        int titleLength = (node.GraphId + " " + node.DisplayName).Length;
        int typeLength = node.TypeName.Length;

        float minimumWidth = Mathf.Max(
            MinWidth,
            Mathf.Max(
                Mathf.Max(titleLength, typeLength) * 7.0f + 36f,
                70f + inputLabelLength * 6.4f + outputLabelLength * 6.4f));
        float minimumHeight = HeaderHeight + TypeLineHeight + SlotBottomPadding + rowCount * 20f;

        float resolvedWidth = width > 1f ? Mathf.Max(width, minimumWidth) : minimumWidth;
        float resolvedHeight = height > 1f ? Mathf.Max(height, minimumHeight) : minimumHeight;
        return new ShaderGraphCanvasNodeLayout(node, x, y, resolvedWidth, resolvedHeight, inputSlots, outputSlots);
    }

    internal Vector2 GetAnchor(int slotId, ShaderGraphSlotDirection direction)
    {
        int rowCount = Mathf.Max(1, Mathf.Max(InputSlots.Count, OutputSlots.Count));
        float rowHeight = Mathf.Max(18f, (Height - SlotTopPadding - SlotBottomPadding) / rowCount);
        int visualIndex = 0;

        Dictionary<int, int> indexMap = direction == ShaderGraphSlotDirection.Input ? inputIndexMap : outputIndexMap;
        if (!indexMap.TryGetValue(slotId, out visualIndex))
        {
            visualIndex = 0;
        }

        float anchorY = Y + SlotTopPadding + rowHeight * (visualIndex + 0.5f);
        return direction == ShaderGraphSlotDirection.Input
            ? new Vector2(X, anchorY)
            : new Vector2(X + Width, anchorY);
    }

    private void BuildIndexMaps()
    {
        for (int index = 0; index < InputSlots.Count; index++)
        {
            inputIndexMap[InputSlots[index].Id] = index;
        }

        for (int index = 0; index < OutputSlots.Count; index++)
        {
            outputIndexMap[OutputSlots[index].Id] = index;
        }
    }
}

internal enum ShaderGraphSlotDirection
{
    Input = 0,
    Output = 1
}
