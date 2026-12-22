using ADMG101.ModApi;
using ADMG101.ModApi.Knowledge;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>
/// Adds the Help tab to a game server's chat. A single-player host hands out no chat tabs, so there the mod does nothing, and
/// a player's own PC never talks to a model.
/// </summary>
public sealed class HelpMod : IMod
{
    public void Load(Mod mod)
    {
        var tab = new HelpTab(mod);
        mod.Provide<IServerReportsUser>(tab);
        mod.Provide<IServerChatTabsUser>(tab);
    }

    private sealed class HelpTab(Mod mod) : IServerChatTabsUser, IServerReportsUser
    {
        private IServerReports? _reports;

        public void Use(IServerReports reports) => _reports = reports;

        public void Use(IServerChatTabs tabs)
        {
            var settings = HelpSettings.Read(mod.Settings);
            var model = new LanguageModel(settings.ModelAddress);
            var filter = settings.FilterAddress is { } address ? new SafetyFilter(new LanguageModel(address)) : null;
            if (filter is null)
            {
                mod.Log.Info("No filter address is set, so questions and answers aren't checked for harmful content.");
            }

            var answers = new Answerer(() => mod.TryGetService<IGameKnowledge>(out var knowledge) ? knowledge : null,
                Prompts.For(settings.Style), model.AskAsync, filter is null ? null : filter.IsHarmfulAsync);
            IServerChatTab? tab = null;
            var desk = new HelpDesk(settings, answers, (account, line) => tab?.Send(account, line) ?? false,
                note => _reports?.Write(note), mod.Log.Warn, TimeProvider.System);
            tab = tabs.Add("help", HelpTexts.Name, new ServerChatLine(HelpTexts.Name, HelpTexts.Opening), desk.Asked);
        }
    }
}
