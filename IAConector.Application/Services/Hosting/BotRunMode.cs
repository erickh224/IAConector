namespace IAConector.Application.Services.Hosting;

public enum BotRunMode {
    NotRunning,
    Autostart,
    Supervisor,
    Bot
}

public static class BotRunModes {

    public static BotRunMode Detect(bool botRunning, bool supervisorRunning, bool managedByAutostart) {
        if(!botRunning && !supervisorRunning) {
            return BotRunMode.NotRunning;
        }

        if(managedByAutostart) {
            return BotRunMode.Autostart;
        }

        return supervisorRunning ? BotRunMode.Supervisor : BotRunMode.Bot;
    }
}