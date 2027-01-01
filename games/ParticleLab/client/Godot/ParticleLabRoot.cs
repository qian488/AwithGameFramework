using System;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Godot;
using Godot;
using ParticleLab.Application;

namespace ParticleLab.Client
{
    public partial class ParticleLabRoot : GameHostNode
    {
        private static readonly string[] PresetNames =
        {
            "StarRingBurst", "FormulaBurst", "Spiral", "ProjectileFan", "Rain", "Snow", "Flame", "StarSparkle", "LightningChain"
        };

        private EffectPreset[] presets;
        private EffectPreview preview;
        private ItemList list;
        private HSlider timeline;
        private Label effectTitle;
        private Label timeLabel;
        private CheckButton autoReplay;
        private int selection;

        protected override void ConfigureHost(GameHost host)
        {
            presets = PresetNames.Select(name => GD.Load<EffectPreset>($"res://Presets/{name}.tres") ??
                throw new InvalidOperationException($"Missing particle preset {name}.")).ToArray();
            BuildInterface();
            SelectEffect(0);
            host.AddModule(new ParticleDemoModule(3, () =>
            {
                if (autoReplay.ButtonPressed && !preview.Paused && !preview.IsContinuous) preview.Replay();
            }));
        }

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (preview == null) return;
            timeline.SetValueNoSignal(preview.Time);
            timeLabel.Text = $"{preview.Time:0.00} / {preview.Duration:0.00} s";
        }

        protected override async Task OnStartedAsync()
        {
            if (!OS.GetCmdlineUserArgs().Contains("--particle-smoke")) return;

            for (var index = 0; index < presets.Length; index++)
            {
                list.Select(index);
                list.EmitSignal(ItemList.SignalName.ItemSelected, index);
                if (selection != index || effectTitle.Text != presets[index].Title)
                    throw new InvalidOperationException("The Godot effect selector did not activate the preset.");
                if (presets[index].Kind == EffectPreset.EffectKind.Burst &&
                    (preview.ParticleCount == 0 || preview.ParticleCount != presets[index].Layers.Sum(layer => layer.Count)))
                    throw new InvalidOperationException($"Particle layers were not imported correctly for {presets[index].Title}.");
            }
            preview.Paused = true;
            timeline.Value = 0.25;
            if (Math.Abs(preview.Time - 0.25) > 0.001)
                throw new InvalidOperationException("The Godot preview timeline did not seek.");
            list.EmitSignal(ItemList.SignalName.ItemSelected, 0);
            preview.Paused = false;
            int countAtStart = preview.ReplayCount;
            await ToSignal(GetTree().CreateTimer(3.25), SceneTreeTimer.SignalName.Timeout);
            if (preview.ReplayCount <= countAtStart)
                throw new InvalidOperationException("The framework TimerScheduler did not replay the effect.");

            await ShutdownAsync();
            GD.Print($"PARTICLE_LAB_PASSED presets={presets.Length} replay={preview.ReplayCount}");
            GetTree().Quit();
        }

        private void SelectEffect(int index)
        {
            selection = index;
            var preset = presets[index];
            preview.Select(preset);
            effectTitle.Text = preset.Title;
            timeline.MaxValue = preview.Duration;
            list.Select(index);
        }

        private void BuildInterface()
        {
            var root = new Control();
            AddChild(root);
            root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var margin = new MarginContainer();
            root.AddChild(margin);
            margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            foreach (string edge in new[] { "left", "top", "right", "bottom" }) margin.AddThemeConstantOverride("margin_" + edge, 22);

            var columns = new HBoxContainer();
            columns.AddThemeConstantOverride("separation", 20);
            margin.AddChild(columns);
            var library = new VBoxContainer { CustomMinimumSize = new Vector2(220, 0) };
            library.AddThemeConstantOverride("separation", 14);
            columns.AddChild(library);
            library.AddChild(Heading("Particle Lab", 26));
            list = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            list.AddThemeFontSizeOverride("font_size", 16);
            list.AddThemeConstantOverride("v_separation", 16);
            foreach (EffectPreset preset in presets) list.AddItem(preset.Title);
            list.ItemSelected += index => SelectEffect((int)index);
            library.AddChild(list);

            var stage = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            stage.AddThemeConstantOverride("separation", 12);
            columns.AddChild(stage);
            effectTitle = Heading("", 21);
            stage.AddChild(effectTitle);
            preview = new EffectPreview
            {
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            stage.AddChild(preview);
            var controls = new HBoxContainer();
            controls.AddThemeConstantOverride("separation", 14);
            stage.AddChild(controls);
            var replay = new Button { Text = "Replay" };
            replay.Pressed += preview.Replay;
            controls.AddChild(replay);
            var pause = new Button { Text = "Pause", ToggleMode = true };
            pause.Toggled += paused =>
            {
                preview.Paused = paused;
                pause.Text = paused ? "Resume" : "Pause";
            };
            controls.AddChild(pause);
            autoReplay = new CheckButton { Text = "Repeat every 3 s", ButtonPressed = true };
            controls.AddChild(autoReplay);
            timeline = new HSlider { Step = 0.01, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            timeline.ValueChanged += time =>
            {
                pause.ButtonPressed = true;
                preview.Seek(time);
            };
            controls.AddChild(timeline);
            timeLabel = new Label { CustomMinimumSize = new Vector2(112, 0), HorizontalAlignment = HorizontalAlignment.Right };
            controls.AddChild(timeLabel);
        }

        private static Label Heading(string text, int size)
        {
            var label = new Label { Text = text };
            label.AddThemeFontSizeOverride("font_size", size);
            return label;
        }
    }
}
