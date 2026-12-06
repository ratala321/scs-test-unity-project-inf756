using System;
using System.Net.Http;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

public class HttpMiniClient : MonoBehaviour
{
    public event Action<string> OnFetchCompleted;
    public event Action OnFetchFailed;

    public async void FetchData(string url)
    {
        try
        {
            string json = await GetTextAsync(url, destroyCancellationToken);
            Debug.Log($"Response: {json}");

            OnFetchCompleted?.Invoke(json);
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"GET failed for '{url}': {ex.Message}");
            OnFetchFailed?.Invoke();
        }
    }

    public static async Awaitable<string> GetTextAsync(string url, CancellationToken ct = default)
    {
        using UnityWebRequest request = UnityWebRequest.Get(url);
        request.timeout = 10;

        await request.SendWebRequest();
        ct.ThrowIfCancellationRequested();

        if (request.result != UnityWebRequest.Result.Success)
        {
            throw new HttpRequestException(
                $"HTTP {(long)request.responseCode} ({request.result}): {request.error}");
        }

        return request.downloadHandler.text;
    }
}
