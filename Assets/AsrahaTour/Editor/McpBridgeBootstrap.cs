using UnityEditor;
using UnityEngine;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// One-shot bridge bootstrap so agents can drive this Editor over the unity-mcp CLI
    /// without anyone clicking through the plugin's first-run setup window. Safe to run
    /// any time; it only enables the plugin's own auto-start pref and starts the bridge.
    /// </summary>
    public static class McpBridgeBootstrap
    {
        public static void EnableAndConnect()
        {
            EditorPrefs.SetBool("MCPForUnity.AutoStartOnLoad", true);
            Debug.Log("[McpBridgeBootstrap] AutoStartOnLoad enabled; deferring bridge start...");

            EditorApplication.delayCall += async () =>
            {
                try
                {
                    bool started = await MCPForUnity.Editor.Services.MCPServiceLocator.Bridge.StartAsync();
                    Debug.Log($"[McpBridgeBootstrap] Bridge.StartAsync -> {started}");
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[McpBridgeBootstrap] bridge start failed: {ex.Message}");
                }
            };
        }
    }
}
