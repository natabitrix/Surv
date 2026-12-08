using UnityEditor;
using UnityEngine;

public static class ComponentNameCopier
{
    [MenuItem("CONTEXT/Component/Copy Component Name", false, 0)]
    private static void CopyComponentName(MenuCommand command)
    {
        // CONTEXT/Component передаёт именно Component, а НЕ GameObject
        Component comp = command.context as Component;
        if (comp == null)
        {
            Debug.LogWarning("[CopyComponentName] Context is not a Component.");
            return;
        }

        string componentName = comp.GetType().Name;
        GUIUtility.systemCopyBuffer = componentName;
        Debug.Log($"✅ Copied to clipboard: {componentName}");
    }
}