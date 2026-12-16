#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Test.Application.TrunkDuel;
using Test.Client.Showcase;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal sealed class TrunkDuelBrowserEvidence : MonoBehaviour
    {
        private static readonly HashSet<string> Labels = new HashSet<string>
        {
            "Action feedback", "Duel result", "Progression status", "M001 Competitive Result", "M001 Competitive Result Progress",
            "M001 Competitive Stats",
            "M001 Competitive Rank", "M001 Season Match Task Caption", "M001 Season Win Task Caption",
            "M001 Leaderboard Own Rank", "M001 Leaderboard Empty", "M001 Leaderboard Error", "M001 Previous Season",
            "M001 Season Task Notice", "M001 Competitive Task Summary", "Sell Hero Caption", "Selected Hero", "Active Blessing",
            "Blessing Option 1 Caption", "Blessing Option 2 Caption", "M001 Owned Heroes",
            "M001 Formation Plan 2 Caption", "M001 Formation Slot 1 Caption"
        };

        private string lastReport;
        private float nextReport;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartEvidence()
        {
            if (!Uri.TryCreate(UnityEngine.Application.absoluteURL, UriKind.Absolute, out var url) ||
                !url.IsLoopback || !url.Query.TrimStart('?').Split('&').Contains("awith-trunk-duel-smoke=1")) return;
            var owner = new GameObject(nameof(TrunkDuelBrowserEvidence));
            DontDestroyOnLoad(owner);
            owner.AddComponent<TrunkDuelBrowserEvidence>();
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime < nextReport) return;
            nextReport = Time.unscaledTime + .15f;
            var hub = FindObjectOfType<ShowcaseHub>();
            var duel = FindObjectOfType<TrunkDuelView>();
            var online = duel?.OnlineState;
            var match = online?.Match ?? duel?.Match?.Capture();
            var controls = FindObjectsOfType<Selectable>().Where(control => control.isActiveAndEnabled && control.transform is RectTransform &&
                !control.name.StartsWith("Your cell ", StringComparison.Ordinal))
                .Select(control => Position(control.name, (RectTransform)control.transform, control.IsInteractable())).ToList();
            if (match != null)
            {
                var canvas = duel.GetComponentInChildren<Canvas>();
                if (canvas != null)
                    foreach (var cell in canvas.GetComponentsInChildren<RectTransform>().Where(item => item.name.StartsWith("Your cell ", StringComparison.Ordinal)))
                        controls.Add(Position(cell.name, cell, true));
            }

            string report = JsonUtility.ToJson(new BrowserReport
            {
                hub = hub?.Phase.ToString() ?? "",
                tutorial = duel?.TutorialStep?.ToString() ?? "",
                phase = match?.Phase.ToString() ?? "",
                round = match?.Round ?? 0,
                winner = match?.Winner ?? -1,
                seat = online?.Seat ?? 0,
                room = online?.RoomCode ?? "",
                paused = online?.Paused ?? false,
                seats = match?.Seats.Select(seat => new SeatReport
                {
                    life = seat.Life,
                    food = seat.Food,
                    ready = seat.Ready,
                    blessing = seat.Blessing?.Id ?? 0,
                    blessingName = seat.Blessing?.Name ?? "",
                    offers = seat.BlessingOffers.Select(offer => new BlessingReport { id = offer.Id, name = offer.Name }).ToArray(),
                    cells = seat.Cells.Select(piece => piece == null ? new PieceReport() : new PieceReport
                    {
                        hero = piece.HeroId, stars = piece.Stars, level = piece.Level
                    }).ToArray()
                }).ToArray(),
                previewed = duel?.PreviewedCells.ToArray(),
                controls = controls.OrderBy(control => control.name, StringComparer.Ordinal).ToArray(),
                labels = FindObjectsOfType<Text>().Where(label => label.isActiveAndEnabled &&
                    (Labels.Contains(label.name) || label.name.StartsWith("M001 Match History Entry ", StringComparison.Ordinal) ||
                     label.name.StartsWith("M001 Leaderboard Row ", StringComparison.Ordinal) ||
                     label.name.StartsWith("M001 Replay ", StringComparison.Ordinal) ||
                     label.name.StartsWith("M001 Activity ", StringComparison.Ordinal) ||
                     label.name.StartsWith("M001 Realm ", StringComparison.Ordinal) ||
                     label.name.StartsWith("M001 Journey ", StringComparison.Ordinal)))
                    .OrderBy(label => label.name, StringComparer.Ordinal)
                    .Select(label => new VisibleLabel { name = label.name, value = label.text }).ToArray()
            });
            if (lastReport == report) return;
            lastReport = report;
            Debug.Log("TRUNK_DUEL_BROWSER " + report);
        }

        private static ControlReport Position(string name, RectTransform rect, bool interactable)
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            return new ControlReport
            {
                name = name,
                x = point.x / Screen.width,
                y = 1f - point.y / Screen.height,
                enabled = interactable
            };
        }

        [Serializable]
        private sealed class BrowserReport
        {
            public string hub, phase, room, tutorial;
            public int round, winner, seat;
            public bool paused;
            public SeatReport[] seats;
            public int[] previewed;
            public ControlReport[] controls;
            public VisibleLabel[] labels;
        }

        [Serializable]
        private sealed class SeatReport
        {
            public int life, food, blessing;
            public bool ready;
            public string blessingName;
            public BlessingReport[] offers;
            public PieceReport[] cells;
        }

        [Serializable]
        private sealed class BlessingReport
        {
            public string name;
            public int id;
        }

        [Serializable]
        private sealed class PieceReport
        {
            public int hero, stars, level;
        }

        [Serializable]
        private sealed class ControlReport
        {
            public string name;
            public float x, y;
            public bool enabled;
        }

        [Serializable]
        private sealed class VisibleLabel
        {
            public string name, value;
        }
    }
}
#endif
