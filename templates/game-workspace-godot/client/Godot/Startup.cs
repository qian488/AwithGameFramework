using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Godot;
using Godot;
using __GAME__.Application;

namespace __GAME__.Client
{
    public sealed partial class Startup : GameHostNode
    {
        protected override void ConfigureHost(GameHost host)
        {
            host.AddModule(new __GAME__Module());
        }

        protected override Task OnStartedAsync()
        {
            GetNode<Label>("Status").Text = "__GAME__ is ready";
            GD.Print("AWITH_GODOT_STARTER_READY");
            return Task.CompletedTask;
        }
    }
}
