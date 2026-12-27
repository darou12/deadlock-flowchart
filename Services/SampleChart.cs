using DeadlockFlowchart.Models;

namespace DeadlockFlowchart.Services;

public static class SampleChart
{
    public static FlowchartDocument Create()
    {
        var doc = new FlowchartDocument { Title = "Deadlock pick flowchart" };

        FlowNode Node(string id, string text, NodeShape shape, double x, double y, params string[] heroes)
        {
            var node = new FlowNode
            {
                Id = id,
                Text = text,
                Shape = shape,
                X = x,
                Y = y,
                HeroIds = [.. heroes]
            };
            doc.Nodes.Add(node);
            return node;
        }

        void Link(string from, string to) =>
            doc.Edges.Add(new FlowEdge { FromId = from, ToId = to });

        Node("dmg", "DMG", NodeShape.Bubble, 180, 70, "haze", "wraith", "seven");
        Node("bans", "Our bans", NodeShape.Bubble, 470, 40, "lady-geist", "yamato");
        Node("dmgslap", "DMG slap", NodeShape.Bubble, 820, 40, "infernus", "lash");
        Node("scout", "Scouting/mobility", NodeShape.Bubble, 40, 190, "grey-talon", "vindicta", "ivy");
        Node("front", "Front to back", NodeShape.Bubble, 250, 210, "abrams", "kelvin", "dynamo", "mo-krill");
        Node("violet", "one violet pick sinclair", NodeShape.Bubble, 500, 200, "sinclair", "violet");
        Node("slop", "Slop Core", NodeShape.Bubble, 760, 190, "viscous", "mina", "pocket", "calico", "rem");
        Node("utility", "Utility slap", NodeShape.Bubble, 1040, 160, "paradox", "mcginnis", "kelvin");
        Node("m1", "M1", NodeShape.Bubble, 40, 340, "haze", "wraith");
        Node("rock", "Rock protection", NodeShape.Bubble, 180, 430, "abrams", "dynamo", "kelvin", "mo-krill", "bebop", "viscous", "yamato");
        Node("space", "Space creation", NodeShape.Bubble, 430, 450, "lash", "abrams", "shiv", "bebop", "mo-krill");
        Node("heavy", "Heavy frontline", NodeShape.Bubble, 700, 430, "abrams", "mo-krill");
        Node("nopick", "No pick", NodeShape.Bubble, 900, 430, "holliday", "mirage");
        Node("options", "Options", NodeShape.Bubble, 1080, 330, "pocket", "sinclair", "mina", "ivy");
        Node("m1b", "M1", NodeShape.RoundedRect, 760, 350);

        Node("jasper", "Jasper", NodeShape.Bubble, 40, 620);
        Node("jasper-core", "Core", NodeShape.RoundedRect, 40, 700, "seven", "paradox", "pocket");
        Node("jasper-flex", "Flexible", NodeShape.RoundedRect, 40, 800, "lash", "mirage", "rem");

        Node("nano", "Nano", NodeShape.Bubble, 250, 620);
        Node("nano-core", "Core", NodeShape.RoundedRect, 250, 700, "viscous", "mina", "sinclair");
        Node("nano-flex", "Flexible", NodeShape.RoundedRect, 250, 800, "dynamo", "graves");

        Node("connor", "Connor", NodeShape.Bubble, 460, 620);
        Node("connor-core", "Core", NodeShape.RoundedRect, 460, 700, "holliday", "bebop", "grey-talon");
        Node("connor-flex", "Flexible", NodeShape.RoundedRect, 460, 800, "haze", "wraith", "yamato", "lady-geist");

        Node("darou", "Darou", NodeShape.Bubble, 670, 620);
        Node("darou-core", "Core", NodeShape.RoundedRect, 670, 700, "kelvin", "paige");
        Node("darou-flex", "Flexible", NodeShape.RoundedRect, 670, 800, "mcginnis", "ivy");

        Node("twisty", "JTwisty", NodeShape.Bubble, 880, 620);
        Node("twisty-core", "Core", NodeShape.RoundedRect, 880, 700, "lash", "shiv");
        Node("twisty-flex", "Flexible", NodeShape.RoundedRect, 880, 800, "abrams", "mo-krill", "victor");

        Node("sodo", "X SoDo", NodeShape.Bubble, 1090, 620);
        Node("sodo-core", "Core", NodeShape.RoundedRect, 1090, 700, "warden", "billy", "drifter");
        Node("sodo-flex", "Flexible", NodeShape.RoundedRect, 1090, 800, "apollo", "venator", "vyper");

        Link("dmg", "front");
        Link("bans", "front");
        Link("bans", "slop");
        Link("dmgslap", "slop");
        Link("scout", "front");
        Link("front", "m1");
        Link("front", "rock");
        Link("front", "space");
        Link("violet", "slop");
        Link("slop", "utility");
        Link("slop", "options");
        Link("slop", "m1b");
        Link("m1b", "heavy");
        Link("m1b", "nopick");
        Link("jasper", "jasper-core");
        Link("jasper-core", "jasper-flex");
        Link("nano", "nano-core");
        Link("nano-core", "nano-flex");
        Link("connor", "connor-core");
        Link("connor-core", "connor-flex");
        Link("darou", "darou-core");
        Link("darou-core", "darou-flex");
        Link("twisty", "twisty-core");
        Link("twisty-core", "twisty-flex");
        Link("sodo", "sodo-core");
        Link("sodo-core", "sodo-flex");

        return doc;
    }
}
