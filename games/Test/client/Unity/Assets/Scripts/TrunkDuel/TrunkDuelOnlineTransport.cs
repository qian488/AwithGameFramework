using Test.Application.TrunkDuel;

#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking;
using UnityEngine;
using UnityEngine.Networking;
#endif

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private static DuelOnlineClient CreateDuelOnlineClient()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!Uri.TryCreate(UnityEngine.Application.absoluteURL, UriKind.Absolute, out var page))
                throw new ArgumentOutOfRangeException(nameof(page), "Open the M001 WebGL build from the local preview server.");
            return new DuelOnlineClient(page, new BrowserDuelTransport());
#else
            return new DuelOnlineClient(ReadOnlinePort());
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private sealed class BrowserDuelTransport : IHttpTransport
        {
            public async Task<TransportResponse> SendAsync(TransportRequest request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                using var webRequest = new UnityWebRequest(request.Uri.AbsoluteUri, request.Method.Method)
                {
                    downloadHandler = new DownloadHandlerBuffer(),
                    redirectLimit = 0
                };
                if (request.Body != null) webRequest.uploadHandler = new UploadHandlerRaw(request.Body);
                if (request.ContentType != null) webRequest.SetRequestHeader("Content-Type", request.ContentType);
                foreach (var header in request.Headers) webRequest.SetRequestHeader(header.Key, header.Value);
                double deadline = Time.realtimeSinceStartupAsDouble + 2;
                var operation = webRequest.SendWebRequest();
                while (!operation.isDone)
                {
                    if (token.IsCancellationRequested || Time.realtimeSinceStartupAsDouble >= deadline)
                    {
                        webRequest.Abort();
                        token.ThrowIfCancellationRequested();
                        throw new OperationCanceledException("The browser request timed out.");
                    }
                    await Task.Yield();
                }

                token.ThrowIfCancellationRequested();
                if (webRequest.responseCode == 0 || webRequest.result == UnityWebRequest.Result.DataProcessingError)
                    throw new HttpRequestException(webRequest.error);
                byte[] body = webRequest.downloadHandler.data;
                if (body != null && body.Length > 64 * 1024)
                    throw new HttpRequestException("The M001 response exceeded 64 KiB.");
                return new TransportResponse((int)webRequest.responseCode, body);
            }
        }
#endif
    }
}
