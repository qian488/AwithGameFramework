using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using BBads.Combat;
using Test.Application.Protocol;
using Test.Domain.BBads;
using UnityEngine;

namespace Test.Client.Combat
{
    internal sealed class BBadsPvpLaneView : MonoBehaviour
    {
        private static readonly Vector3 StageCenter = new Vector3(0, 300, 0);
        private static readonly Color[] SideColors = { new Color(.30f, .75f, .91f), new Color(.98f, .48f, .38f) };
        private readonly Dictionary<int, Cat> cats = new Dictionary<int, Cat>();
        private readonly Dictionary<int, SpriteRenderer> shots = new Dictionary<int, SpriteRenderer>();
        private readonly Stack<Cat> catPool = new Stack<Cat>();
        private readonly Stack<SpriteRenderer> shotPool = new Stack<SpriteRenderer>();
        private readonly List<int> retired = new List<int>();
        private readonly HashSet<int> visibleIds = new HashSet<int>();
        private readonly SpriteRenderer[] baseFills = new SpriteRenderer[2];
        private readonly SpriteRenderer[] bases = new SpriteRenderer[2];
        private Camera lens;
        private CameraClearFlags previousClear;
        private Color previousBackground;
        private Sprite flat, catSprite, projectile;
        private bool previousOrthographic;
        private float previousSize;
        private bool showing;

        internal int ActiveCount => cats.Count + shots.Count;
        internal int CreatedCount { get; private set; }
        internal int ReusedCount { get; private set; }
        internal int ReturnedCount { get; private set; }
        internal BBadsLaneState State { get; private set; }

        internal void Initialize(Camera camera)
        {
            lens = camera;
            transform.position = StageCenter;
            flat = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height),
                new Vector2(.5f, .5f), Texture2D.whiteTexture.width);
            catSprite = LoadSprite("BBads/Items/Cat_Gangster1");
            projectile = LoadSprite("BBads/projectile/CatGangster1");
            Rectangle("Backdrop", new Vector2(0, -.25f), new Vector2(16, 4), new Color(.09f, .14f, .19f), -20);
            Rectangle("Lane", new Vector2(0, -.35f), new Vector2(7.8f, .12f), new Color(.23f, .39f, .46f), -10);
            for (int side = 0; side < 2; side++)
            {
                float x = BBadsBattleLane.PositionOfBase(side);
                bases[side] = Rectangle("Base " + (side + 1), new Vector2(x, .15f), new Vector2(.62f, 1),
                    SideColors[side], -5);
                Rectangle("Base health background", new Vector2(x, .84f), new Vector2(.70f, .09f), Color.black, -4);
                baseFills[side] = Rectangle("Base health", new Vector2(x, .84f), new Vector2(.66f, .06f), SideColors[side], -3);
            }
        }

        internal void Show()
        {
            if (!showing)
            {
                previousOrthographic = lens.orthographic;
                previousSize = lens.orthographicSize;
                previousClear = lens.clearFlags;
                previousBackground = lens.backgroundColor;
                showing = true;
                gameObject.SetActive(true);
            }
            lens.orthographic = true;
            lens.orthographicSize = Mathf.Max(3.4f, 4.45f / Mathf.Max(.4f, lens.aspect));
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(.07f, .10f, .14f);
            lens.transform.SetPositionAndRotation(StageCenter + new Vector3(0, 0, -12), Quaternion.identity);
        }

        internal void Apply(BBadsLaneState state)
        {
            State = state;
            visibleIds.Clear();
            foreach (var unit in state.Units) visibleIds.Add(unit.Id);
            retired.Clear();
            foreach (int id in cats.Keys) if (!visibleIds.Contains(id)) retired.Add(id);
            foreach (int id in retired) ReleaseCat(id);
            foreach (var unit in state.Units)
            {
                if (!cats.TryGetValue(unit.Id, out var cat))
                {
                    cat = RentCat();
                    cat.Health = (float)unit.Health;
                    cat.Position = (float)unit.Position;
                    cat.View.gameObject.SetActive(true);
                    cat.Mark.color = SideColors[unit.Side];
                    cats.Add(unit.Id, cat);
                }
                bool walking = Mathf.Abs(cat.Position - (float)unit.Position) > .001f;
                // The Gangster Cat rig faces right before UnitView applies its facing flip.
                cat.View.SetFacingByDirection(unit.Side == 0 ? Vector2.left : Vector2.right);
                if (unit.Attacking)
                {
                    if (!cat.Attacking) cat.View.PlayAttack();
                }
                else if (walking) cat.View.PlayWalk();
                else cat.View.PlayIdle();
                if ((float)unit.Health < cat.Health) cat.View.FlashHit();
                cat.Health = (float)unit.Health;
                cat.Attacking = unit.Attacking;
                cat.Position = (float)unit.Position;
                cat.View.transform.localPosition = new Vector3(cat.Position, unit.Side == 0 ? 0 : .20f, 0);
                cat.Mark.transform.localScale = new Vector3(.42f * Mathf.Clamp01(cat.Health / (float)unit.MaxHealth), .045f, 1);
            }
            visibleIds.Clear();
            foreach (var shot in state.Projectiles) visibleIds.Add(shot.Id);
            retired.Clear();
            foreach (int id in shots.Keys) if (!visibleIds.Contains(id)) retired.Add(id);
            foreach (int id in retired) ReleaseShot(id);
            foreach (var shot in state.Projectiles)
            {
                if (!shots.TryGetValue(shot.Id, out var view))
                {
                    view = RentShot();
                    view.color = SideColors[shot.Side];
                    view.flipX = shot.Side == 1;
                    view.gameObject.SetActive(true);
                    shots.Add(shot.Id, view);
                }
                view.transform.localPosition = new Vector3((float)shot.Position, shot.Side == 0 ? .35f : .55f, 0);
            }
        }

        internal void SetBaseHealth(int side, float health)
        {
            var fill = baseFills[side].transform;
            fill.localScale = new Vector3(.66f * Mathf.Clamp01(health / BBadsBattleLane.BaseHealth), .06f, 1);
            bases[side].color = health > 0 ? SideColors[side] : new Color(.21f, .24f, .27f);
        }

        internal void Capture(string path)
        {
            Show();
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var previousTarget = lens.targetTexture;
            var previousActive = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                lens.targetTexture = target;
                lens.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                bool cyan = pixels.Any(pixel => pixel.b > 130 && pixel.b > pixel.r + 55 && pixel.g > 100);
                bool coral = pixels.Any(pixel => pixel.r > 170 && pixel.r > pixel.b + 60);
                if (!cyan || !coral) throw new InvalidDataException("The BBads lane capture is missing its two colored bases.");
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                lens.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                Destroy(image);
            }
        }

        internal void Clear()
        {
            State = null;
            foreach (int id in cats.Keys.ToArray()) ReleaseCat(id);
            foreach (int id in shots.Keys.ToArray()) ReleaseShot(id);
            if (!showing) return;
            lens.orthographic = previousOrthographic;
            lens.orthographicSize = previousSize;
            lens.clearFlags = previousClear;
            lens.backgroundColor = previousBackground;
            showing = false;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (flat != null) Destroy(flat);
        }

        private Cat RentCat()
        {
            if (catPool.Count != 0)
            {
                ReusedCount++;
                return catPool.Pop();
            }
            var model = new GameObject("Synced Gangster Cat");
            model.transform.SetParent(transform, false);
            var view = model.AddComponent<UnitView>();
            view.SetFallback(catSprite);
            view.SetSpine("BBads/characterSpine/CatGangster1");
            var mark = Rectangle("Unit health", new Vector2(0, .72f), new Vector2(.42f, .045f), Color.white, 20);
            mark.transform.SetParent(model.transform, false);
            CreatedCount++;
            return new Cat(view, mark);
        }

        private SpriteRenderer RentShot()
        {
            if (shotPool.Count != 0)
            {
                ReusedCount++;
                return shotPool.Pop();
            }
            var shot = Rectangle("Synced projectile", Vector2.zero, new Vector2(.2f, .2f), Color.white, 22);
            if (projectile != null)
            {
                shot.sprite = projectile;
                shot.transform.localScale = Vector3.one * (.23f / Mathf.Max(.001f, projectile.bounds.size.x));
            }
            CreatedCount++;
            return shot;
        }

        private void ReleaseCat(int id)
        {
            var cat = cats[id];
            cats.Remove(id);
            cat.View.gameObject.SetActive(false);
            cat.Attacking = false;
            catPool.Push(cat);
            ReturnedCount++;
        }

        private void ReleaseShot(int id)
        {
            var shot = shots[id];
            shots.Remove(id);
            shot.gameObject.SetActive(false);
            shotPool.Push(shot);
            ReturnedCount++;
        }

        private SpriteRenderer Rectangle(string label, Vector2 position, Vector2 size, Color color, int order)
        {
            var item = new GameObject(label);
            item.transform.SetParent(transform, false);
            item.transform.localPosition = position;
            item.transform.localScale = new Vector3(size.x, size.y, 1);
            var view = item.AddComponent<SpriteRenderer>();
            view.sprite = flat;
            view.color = color;
            view.sortingOrder = order;
            return view;
        }

        private static Sprite LoadSprite(string path) =>
            Resources.Load<Sprite>(path) ?? Resources.LoadAll<Sprite>(path).FirstOrDefault();

        private sealed class Cat
        {
            public Cat(UnitView view, SpriteRenderer mark) { View = view; Mark = mark; }
            public UnitView View { get; }
            public SpriteRenderer Mark { get; }
            public float Health;
            public float Position;
            public bool Attacking;
        }
    }
}
