using System;
using System.Net;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class McpBridgeServer
{
    private static HttpListener listener;
    private static Thread serverThread;
    private const int Port = 8080;

    static McpBridgeServer()
    {
        StartServer();
        AssemblyReloadEvents.beforeAssemblyReload += StopServer;
        EditorApplication.quitting += StopServer;
    }

    private static void StartServer()
    {
        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{Port}/");
            listener.Start();

            serverThread = new Thread(ListenRequests) { IsBackground = true };
            serverThread.Start();
            Debug.Log($"[MCP Bridge] Server activ pe http://localhost:{Port}/");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[MCP Bridge] Nu s-a putut porni serverul: {ex.Message}");
        }
    }

    private static void StopServer()
    {
        try
        {
            listener?.Stop();
            serverThread?.Abort();
        }
        catch { }
    }

    private static void ListenRequests()
    {
        while (listener != null && listener.IsListening)
        {
            try
            {
                var context = listener.GetContext();
                ThreadPool.QueueUserWorkItem(_ => ProcessRequest(context));
            }
            catch { }
        }
    }

    private static void ProcessRequest(HttpListenerContext context)
    {
        string path = context.Request.Url.AbsolutePath.ToLowerInvariant();
        string responseText = "{}";

        if (path == "/hierarchy")
        {
            EditorApplication.delayCall += () =>
            {
                var rootObjects = SceneManager.GetActiveScene().GetRootGameObjects();
                var sb = new StringBuilder("[");
                for (int i = 0; i < rootObjects.Length; i++)
                {
                    sb.Append($"\"{rootObjects[i].name}\"");
                    if (i < rootObjects.Length - 1) sb.Append(",");
                }
                sb.Append("]");
                SendResponse(context, sb.ToString());
            };
            return;
        }

        SendResponse(context, responseText);
    }

    private static void SendResponse(HttpListenerContext context, string responseString)
    {
        try
        {
            byte[] buffer = Encoding.UTF8.GetBytes(responseString);
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = buffer.Length;
            context.Response.OutputStream.Write(buffer, 0, buffer.Length);
            context.Response.OutputStream.Close();
        }
        catch { }
    }
}