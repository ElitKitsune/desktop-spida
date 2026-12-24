using System;
using System.Collections.Generic;

namespace DesktopSpider.Model
{
    public enum Behavior
    {
        Idle, Walking, Climbing, Exploring, SearchingForNest, BuildingWeb, MaintainingWeb,
        Hunting, Resting, Sleeping, Curious, Escaping, Interacting
    }

    public enum StrandKind { Bridge = 0, Spoke = 1, Frame = 2, Spiral = 3, Mooring = 4 }

    public class Needs
    {
        public double Energy = 0.85;
        public double Hunger = 0.25;
        public double Curiosity = 0.6;
        public double Comfort = 0.5;
        public double WebIntegrity = 0.0;
        public double Trust = 0.3;
    }

    public class Personality
    {
        public double Boldness = 0.5;     // tolerance to the cursor, willingness to explore far
        public double Inquisitive = 0.5;  // curiosity growth rate
        public double Laziness = 0.5;     // idle / rest preference
        public double Sociability = 0.5;  // tendency to seek the user
        public double Tidiness = 0.5;     // urgency of web maintenance
        public double SpeedFactor = 1.0;  // individual walking speed
        public double ClimbLove = 0.5;    // preference for edges
        public double NightOwl = 0.5;     // sleep timing preference
        public int PreferredCorner = 0;   // 0 TL, 1 TR, 2 BR, 3 BL
    }

    /// <summary>Preferences that drift over the spider's life based on experience.</summary>
    public class Preferences
    {
        public double LikesPetting = 0.5;
        public double LikesHandling = 0.3;
        public double CursorTolerance = 0.4;
        public double ExplorerDrift = 0.0;
        public double HomeBody = 0.5;
        public double[] CornerAffinity = new double[4];
    }

    public class StrandData
    {
        public double X1, Y1, X2, Y2;
        public StrandKind Kind;
        public bool Built;
        public bool Damaged;
        public int DepthLayer;    // 0 = deep 3D back-scaffolding, 1 = main corner web, 2 = foreground anchor
        public double Sag;        // parabolic sag in pixels (for realistic catenary silk)
        public int CableGroup;    // >0 => atomic edge-to-edge cable spun by hugging the corner borders
    }

    public class WebData
    {
        public int GeometryVersion = 4;
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string ParentWebId;     // null for primary corner web; parent web Id when welded onto an existing web
        public int AttachSide;         // 0 = corner root, 1 = attached along horizontal edge, 2 = attached along vertical edge
        public string Monitor = "";
        public int Corner;
        public double CornerX, CornerY;
        public double HubX, HubY;
        public double Radius;
        public double Scale = 1;
        public int Level = 1;
        public double SpiralPhi;
        public double SpiralInner;
        public double SpiralSpacing;
        public List<double> RimX = new List<double>();
        public List<double> RimY = new List<double>();
        public List<double> PolyX = new List<double>();
        public List<double> PolyY = new List<double>();
        public List<double> WeldX = new List<double>();
        public List<double> WeldY = new List<double>();
        public List<double> SpokeAngles = new List<double>();
        public List<double> SpokeLengths = new List<double>();
        public List<StrandData> Strands = new List<StrandData>();
        public DateTime Created = DateTime.Now;
    }

    public class HistoryEntry
    {
        public DateTime Time;
        public string Text;
    }

    public class Stats
    {
        public int TimesFed, TimesPetted, TimesPickedUp, PreyCaught, StrandsSpun, WebsBuilt, Repairs, Naps;
    }

    public class AppSettings
    {
        public bool AlwaysOnTop = true;
        public bool ShowWebs = true;
        public bool AllowInteraction = true;
        public bool CanTearWebs = true;
        public bool ShowActivityLabel = true;
        public bool StartWithWindows = false;
        public bool WildInsects = true;
    }

    public class SaveData
    {
        public int Version = 2;
        public string Name = "Webster";
        public string Species = "GardenOrbWeaver";
        public DateTime Born = DateTime.Now;
        public DateTime LastSaved = DateTime.Now;
        public double PosX = double.NaN, PosY = double.NaN, Heading;
        public Needs Needs = new Needs();
        public Personality Personality = new Personality();
        public Preferences Preferences = new Preferences();
        public List<WebData> Webs = new List<WebData>();
        public string NestWebId;
        public Dictionary<string, double> BehaviorSeconds = new Dictionary<string, double>();
        public List<HistoryEntry> History = new List<HistoryEntry>();
        public Stats Stats = new Stats();
        public AppSettings Settings = new AppSettings();
    }
}
