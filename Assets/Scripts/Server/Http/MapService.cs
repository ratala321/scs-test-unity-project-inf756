using UnityEngine;

public class MapService : MonoBehaviour
{
    [SerializeField] private HttpMiniClient client;
    [SerializeField] private string url = "http://127.0.0.1:5000/";

    void Start()
    {
        Debug.Log("Map service start, fetching maps...");
        client.OnFetchCompleted += OnFetchCompleted;
        client.FetchData(url);
    }

    private void OnDestroy()
    {
        client.OnFetchCompleted -= OnFetchCompleted;
    }

    void OnFetchCompleted(string json)
    {
        Debug.Log($"Fetching maps completed : {json}");
        // TODO: parse map :)
    }
}
