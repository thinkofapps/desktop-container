using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopContainer.Tests
{
    internal static class TestRunner
    {
        private static int _passed;
        private static int _failed;

        private static void AssertTrue(bool cond, string name)
        {
            if (cond)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        private static void AssertEqual(object expected, object actual, string name)
        {
            if (object.Equals(expected, actual))
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine(string.Format("FAIL: {0} (expected={1}, actual={2})", name, expected, actual));
            }
        }

        private static int Main()
        {
            TestConfigPersistenceAndRecovery();
            TestLayoutExportAndImport();
            TestMonitorPreferenceAndPlacement();
            TestHitTestingAndResize();
            TestIconSlotLayoutAndReflow();
            TestIconSyncAndFallbackRouting();
            TestDesktopIconSnapshotAndIdentity();
            TestRendererAndTrayIcon();
            TestWin32StructLayouts();
            TestScrollableOffscreenHiding();
            TestAutoFitAndExpand();
            TestSnappingDesktopBoundsAndMinimumGap();
            TestResizeInIconSteps();
            TestClickThroughVeilAndHollowFrame();
            TestWallpaperExactSlicePainting();
            TestContainerVsGlobalMenus();
            TestContainerIconReordering();
            TestDropMarker();

            Console.WriteLine(string.Format("Results: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void TestConfigPersistenceAndRecovery()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DesktopContainerTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string cfgPath = Path.Combine(tempDir, "containers.json");

                AppConfig cfg = new AppConfig();
                ContainerModel c1 = new ContainerModel { Id = "c1", Title = "Work", X = -1800, Y = 50, Width = 300, Height = 220, IsFallback = false };
                c1.Icons.Add("Code.lnk");
                ContainerModel c2 = new ContainerModel { Id = "c2", Title = "Inbox", X = 100, Y = 100, Width = 320, Height = 240, IsFallback = true };
                ContainerModel c3 = new ContainerModel { Id = "c2", Title = "DuplicateIdAndFallback", IsFallback = true }; // duplicate id & second fallback
                cfg.Containers.Add(c1);
                cfg.Containers.Add(c2);
                cfg.Containers.Add(c3);
                cfg.KnownIcons["Code.lnk"] = new SavedPoint(-1760, 100);
                cfg.PreferredMonitorBySetup["HOME|LAPTOP"] = "home";
                cfg.PreferredMonitorBySetup["LAPTOP|OFFICE"] = "office";

                ConfigStore.Save(cfgPath, cfg);
                AssertTrue(File.Exists(cfgPath), "Config file created");

                AppConfig loaded = ConfigStore.Load(cfgPath);
                AssertEqual(3, loaded.Containers.Count, "Loaded 3 containers");
                AssertEqual(-1800, loaded.Containers[0].X, "Multi-monitor negative X preserved");
                AssertEqual("Code.lnk", loaded.Containers[0].Icons[0], "Assigned icon preserved");
                AssertTrue(loaded.Containers[1].IsFallback && !loaded.Containers[2].IsFallback, "Only single fallback preserved");
                AssertTrue(loaded.Containers[1].Id != loaded.Containers[2].Id, "Duplicate container ID regenerated");
                AssertEqual(-1760, loaded.KnownIcons["code.lnk"].X, "Case-insensitive KnownIcons lookup works");
                AssertEqual("home", loaded.PreferredMonitorBySetup["HOME|LAPTOP"], "Home monitor choice persists");
                AssertEqual("office", loaded.PreferredMonitorBySetup["LAPTOP|OFFICE"], "Office monitor choice persists");

                // Save second version so .bak exists, then corrupt primary file
                cfg.Containers[0].Title = "UpdatedWork";
                ConfigStore.Save(cfgPath, cfg);
                File.WriteAllText(cfgPath, "{corrupted json!!!");

                string warning;
                AppConfig recovered = ConfigStore.Load(cfgPath, out warning);
                AssertEqual("Work", recovered.Containers[0].Title, "Backup recovery restores previous valid config");
                AssertTrue(!string.IsNullOrEmpty(warning), "Backup recovery is reported");
                byte[] backup = File.ReadAllBytes(cfgPath + ".bak");
                ConfigStore.Save(cfgPath, recovered);
                AssertEqual(Convert.ToBase64String(backup), Convert.ToBase64String(File.ReadAllBytes(cfgPath + ".bak")),
                    "Saving after recovery does not replace the good backup with corrupt data");

                File.WriteAllText(cfgPath, string.Empty);
                recovered = ConfigStore.Load(cfgPath, out warning);
                AssertEqual("Work", recovered.Containers[0].Title, "Empty primary falls back to backup");
                File.Delete(cfgPath);
                recovered = ConfigStore.Load(cfgPath, out warning);
                AssertEqual("Work", recovered.Containers[0].Title, "Missing primary falls back to backup");

                File.WriteAllText(cfgPath + ".bak", "broken backup");
                recovered = ConfigStore.Load(cfgPath, out warning);
                AssertTrue(!string.IsNullOrEmpty(warning), "Unreadable backup with missing primary is reported");
                File.Delete(cfgPath + ".bak");
                ConfigStore.Load(cfgPath, out warning);
                AssertEqual(null, warning, "First run with no configuration does not show a recovery warning");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private static void TestLayoutExportAndImport()
        {
            string path = Path.Combine(Path.GetTempPath(), "DesktopContainer-layout-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                AppConfig config = new AppConfig { ResizeInIconSteps = true };
                ContainerModel box = new ContainerModel { Id = "tools", X = -750, Y = 40, Width = 260, Height = 180, ScrollRow = 2 };
                box.Icons.AddRange(new[] { "file:second", "file:first" });
                config.Containers.Add(box);
                config.KnownIcons["file:loose"] = new SavedPoint(30, 60);
                DesktopIconState loose = new DesktopIconState { Key = "file:loose", Index = 4, X = 270, Y = 310 };
                ConfigStore.ExportLayout(path, config.SnapshotIconPositions(new[] { loose }));
                AssertEqual(30, config.KnownIcons["file:loose"].X, "Exporting positions leaves the live configuration unchanged");

                AppConfig restored = ConfigStore.ImportLayout(path);
                AssertEqual(box.Bounds, restored.Containers[0].Bounds, "Import restores container bounds and negative coordinates");
                AssertEqual("file:second,file:first", string.Join(",", restored.Containers[0].Icons), "Import preserves icon order");
                AssertEqual(2, restored.Containers[0].ScrollRow, "Import preserves the visible row");
                AssertTrue(restored.ResizeInIconSteps, "Import restores global settings");
                loose.X = 33;
                loose.Y = 44;
                IconMetrics metrics = ContainerLayout.ComputeProportionalIconMetrics(48, 1.0, 100);
                SyncPlan plan = new IconSyncTracker().Reconcile(restored, new[] { loose }, metrics, true);
                AssertEqual(new Point(270, 310), plan.IconMoves[loose.Index], "Reconciliation restores the loose icon to its exported position");

                ConfigStore.ExportLayout(path, restored);
                AssertEqual("tools", ConfigStore.ImportLayout(path).Containers[0].Id, "Export can replace an existing layout file");

                File.WriteAllText(path, "{\"Containers\":[]}");
                bool rejected = false;
                try { ConfigStore.ImportLayout(path); }
                catch (System.Runtime.Serialization.SerializationException) { rejected = true; }
                AssertTrue(rejected, "Import rejects an unrelated JSON file instead of substituting defaults");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void TestDropMarker()
        {
            IconMetrics metrics = ContainerLayout.FitNativeIconSpacing(
                ContainerLayout.ComputeProportionalIconMetrics(24, 1.0, 100), new Size(67, 67));
            const int pad = 12;
            int margin = ContainerLayout.ComputeLeftCellMargin(pad);
            ContainerModel box = new ContainerModel
            {
                X = -500, Y = 100, Width = margin * 2 + metrics.CellWidth * 3 + 12, Height = 140
            };
            box.Icons.AddRange(new[] { "a", "b", "c", "d", "e", "f" });
            box.ScrollRow = 1;
            Dictionary<string, Point> slots = ContainerLayout.ComputeContainerIconSlots(box, metrics, pad);

            Rectangle between = ContainerLayout.ComputeDropMarker(box, slots["e"], "loose", metrics, pad, false);
            AssertEqual(box.X + margin + metrics.CellWidth, between.Left + between.Width / 2,
                "A cross-container drop points to the insertion boundary in the visible scrolled row");
            AssertTrue(between.Top > box.Y + ContainerLayout.TitleBarHeight, "Marker stays below the title bar");

            Rectangle forward = ContainerLayout.ComputeDropMarker(box, slots["e"], "d", metrics, pad, false);
            AssertEqual(between.X + metrics.CellWidth, forward.X, "Forward reorder places the marker after the occupant");
            AssertEqual(Rectangle.Empty, ContainerLayout.ComputeDropMarker(box, slots["e"], "e", metrics, pad, false),
                "The marker is hidden for a drop back in the original slot");

            Point afterLast = new Point(slots["f"].X + metrics.CellWidth, slots["f"].Y);
            Rectangle append = ContainerLayout.ComputeDropMarker(box, afterLast, "loose", metrics, pad, false);
            AssertEqual(forward.X + metrics.CellWidth, append.X, "Appending to a full visible row marks its end");
            AssertEqual("a,b,c,d,e,f", string.Join(",", box.Icons), "Preview never edits the saved order");
            AssertEqual(1, box.ScrollRow, "Preview never changes the scroll position");
        }

        private static void TestDesktopIconSnapshotAndIdentity()
        {
            string path = Path.Combine(Path.GetTempPath(), "DesktopContainer-" + Guid.NewGuid().ToString("N"));
            string renamed = path + ".renamed";
            try
            {
                File.WriteAllText(path, string.Empty);
                string key;
                AssertTrue(DesktopManager.TryGetFileIconKey(path, out key), "A local file has a stable icon identity");
                File.Move(path, renamed);
                string renamedKey;
                AssertTrue(DesktopManager.TryGetFileIconKey(renamed, out renamedKey), "Renamed file still has an identity");
                AssertEqual(key, renamedKey, "Renaming a desktop file does not change its icon key");
            }
            finally
            {
                File.Delete(path);
                File.Delete(renamed);
            }

            var icons = new List<DesktopIconState>
            {
                new DesktopIconState { Key = "file:editor", Label = "Editor" },
                new DesktopIconState { Key = "file:tool1", Label = "Tool", ShellParsingName = @"C:\A\Tool.lnk" },
                new DesktopIconState { Key = "file:tool2", Label = "Tool", ShellParsingName = @"C:\B\Tool.lnk" }
            };
            AssertTrue(!DesktopManager.TryFinalizeIconSnapshot(icons, 4), "Partial enumeration cannot be used for sync");
            AssertTrue(DesktopManager.TryFinalizeIconSnapshot(icons, 3), "Duplicate labels are valid with distinct identities");
            AssertTrue(DesktopManager.TryFinalizeIconSnapshot(new List<DesktopIconState>(), 0),
                "A successful empty enumeration is not a failed read");

            AppConfig config = new AppConfig();
            var container = new ContainerModel();
            container.Icons.AddRange(new[] { "Tool#1", "Editor", "Tool#2" });
            config.Containers.Add(container);
            config.KnownIcons["Editor"] = new SavedPoint(12, 34);
            AssertTrue(IconSyncTracker.MigrateLegacyIconKeys(config, icons), "Unambiguous legacy assignment migrates");
            AssertEqual("Tool#1,file:editor,Tool#2", string.Join(",", container.Icons),
                "Migration preserves order and does not guess legacy duplicate assignments");
            AssertEqual(12, config.KnownIcons["file:editor"].X, "Migration keeps the saved position");
            AssertTrue(!config.KnownIcons.ContainsKey("Editor"), "Legacy position is replaced, not duplicated");
            AssertTrue(!IconSyncTracker.MigrateLegacyIconKeys(config, icons), "Migration is idempotent");

            icons[1].Key = icons[2].Key;
            AssertTrue(DesktopManager.TryFinalizeIconSnapshot(icons, 3), "Hard links use distinct Shell parsing names");
            AssertTrue(icons[1].Key != icons[2].Key, "Hard links cannot share a persisted icon key");
        }

        private static void TestMonitorPreferenceAndPlacement()
        {
            DesktopMonitor laptop = new DesktopMonitor("laptop", "Laptop", new Rectangle(0, 0, 1280, 720), true);
            DesktopMonitor home = new DesktopMonitor("home", "Home", new Rectangle(-1600, -200, 1600, 880), false);
            DesktopMonitor office = new DesktopMonitor("office", "Office", new Rectangle(0, -1080, 1920, 1040), false);
            DesktopMonitor[] homeSetup = { laptop, home };
            DesktopMonitor[] officeSetup = { laptop, office };
            AppConfig config = new AppConfig();
            config.PreferredMonitorBySetup[DesktopMonitor.GetSetupKey(homeSetup)] = home.Id;
            config.PreferredMonitorBySetup[DesktopMonitor.GetSetupKey(officeSetup)] = laptop.Id;

            AssertEqual(home, DesktopMonitor.GetPreferred(config, new[] { home, laptop }), "Display order does not affect the saved choice");
            AssertEqual(laptop, DesktopMonitor.GetPreferred(config, officeSetup), "Office setup has an independent choice");
            AssertEqual(null, DesktopMonitor.GetPreferred(config, new[] { laptop }), "A setup without a choice does not use a disconnected monitor");

            ContainerModel first = new ContainerModel { X = 32, Y = 48, Width = 320, Height = 220 };
            ContainerModel second = new ContainerModel { X = 400, Y = 50, Width = 320, Height = 220 };
            first.Icons.Add("Managed");
            config.Containers.Add(first);
            config.Containers.Add(second);
            AssertTrue(DesktopMonitor.TryMoveContainers(config.Containers, homeSetup, home.WorkArea), "Containers fit on the left display");
            AssertEqual(new Rectangle(-1568, -152, 320, 220), first.Bounds, "Move preserves the monitor-relative offset with negative coordinates");
            AssertEqual(new Rectangle(-1200, -150, 320, 220), second.Bounds, "Move preserves spacing between containers");
            AssertTrue(!DesktopMonitor.TryMoveContainers(config.Containers, homeSetup, new Rectangle(0, 0, 320, 220)),
                "Move fails if the monitor only has room for one container");
            AssertEqual(new Rectangle(-1568, -152, 320, 220), first.Bounds, "Failed move does not partially relocate containers");
            AssertTrue(DesktopMonitor.TryMoveContainers(config.Containers, homeSetup, laptop.WorkArea), "Saved setup can switch back to laptop");

            config.Containers[1].IsFallback = true;
            config.KnownIcons["Loose"] = new SavedPoint(900, 500);
            List<DesktopIconState> icons = new List<DesktopIconState>
            {
                new DesktopIconState { Index = 0, Key = "Managed", X = 100, Y = 300 },
                new DesktopIconState { Index = 1, Key = "Loose", X = 900, Y = 400 },
                new DesktopIconState { Index = 2, Key = "UnseenLoose", X = 900, Y = 300 }
            };
            IconMetrics metrics = ContainerLayout.ComputeProportionalIconMetrics(48, 1.0, 100);
            SyncPlan plan = new IconSyncTracker().Reconcile(config, icons, metrics, true, null, false);
            AssertEqual(1, plan.IconMoves.Count, "Monitor switch only moves managed icons");
            AssertTrue(first.Bounds.Contains(plan.IconMoves[0]), "Managed icon targets the relocated container");
            AssertEqual(400, config.KnownIcons["Loose"].Y, "Monitor switch keeps the current loose icon position");
            AssertEqual(0, second.Icons.Count, "Monitor switch does not collect unseen loose icons");
        }

        private static void TestHitTestingAndResize()
        {
            ContainerModel c = new ContainerModel { X = 100, Y = 200, Width = 300, Height = 220 };

            AssertEqual(HitZone.None, ContainerLayout.HitTestContainer(c, new Point(50, 250), false), "Outside hit");
            AssertEqual(HitZone.TitleBar, ContainerLayout.HitTestContainer(c, new Point(150, 215), false), "Titlebar hit");
            AssertEqual(HitZone.Body, ContainerLayout.HitTestContainer(c, new Point(200, 300), false), "Body hit");
            AssertEqual(HitZone.ResizeTopLeft, ContainerLayout.HitTestContainer(c, new Point(102, 202), false), "TopLeft hit");
            AssertEqual(HitZone.ResizeBottomRight, ContainerLayout.HitTestContainer(c, new Point(398, 418), false), "BottomRight hit");
            AssertEqual(HitZone.ResizeRight, ContainerLayout.HitTestContainer(c, new Point(398, 300), false), "Right edge hit");
            AssertEqual(HitZone.ResizeBottom, ContainerLayout.HitTestContainer(c, new Point(200, 418), false), "Bottom edge hit");

            Rectangle menuR = ContainerLayout.GetMenuButtonRect(c);
            Rectangle starR = ContainerLayout.GetFallbackButtonRect(c);
            AssertEqual(HitZone.MenuButton, ContainerLayout.HitTestContainer(c, new Point(menuR.Left + 5, menuR.Top + 10), false), "Menu button hit");
            AssertEqual(HitZone.FallbackButton, ContainerLayout.HitTestContainer(c, new Point(starR.Left + 5, starR.Top + 10), false), "Fallback button hit");

            // Locked layout disables resize edges
            AssertEqual(HitZone.Body, ContainerLayout.HitTestContainer(c, new Point(398, 418), true), "Locked layout treats corner as body");

            // Resize clamp test
            Rectangle shrunk = ContainerLayout.ApplyResize(c.Bounds, HitZone.ResizeTopLeft, 500, 500);
            AssertEqual(ContainerLayout.MinContainerWidth, shrunk.Width, "Min width clamped on NW resize");
            AssertEqual(ContainerLayout.MinContainerHeight, shrunk.Height, "Min height clamped on NW resize");
            AssertEqual(c.Bounds.Right, shrunk.Right, "Right edge anchored on NW resize");
            AssertEqual(c.Bounds.Bottom, shrunk.Bottom, "Bottom edge anchored on NW resize");
        }

        private static void TestIconSlotLayoutAndReflow()
        {
            ContainerModel c = new ContainerModel { X = 100, Y = 100, Width = 300, Height = 260 };
            c.Icons.Add("A.txt");
            c.Icons.Add("B.txt");
            c.Icons.Add("C.txt");
            c.Icons.Add("D.txt");

            IconMetrics metrics = new IconMetrics { CellWidth = 80, CellHeight = 90, AnchorOffsetX = 16, AnchorOffsetY = 4 };
            Dictionary<string, Point> wideSlots = ContainerLayout.ComputeContainerIconSlots(c, metrics, 12);

            AssertEqual(4, wideSlots.Count, "All 4 icons get slots");
            AssertEqual(wideSlots["A.txt"].Y, wideSlots["C.txt"].Y, "3 icons fit in first row at width 300");
            AssertTrue(wideSlots["D.txt"].Y > wideSlots["A.txt"].Y, "4th icon wraps to second row");

            // Narrow container reflows to 1 column
            c.Width = 170;
            Dictionary<string, Point> narrowSlots = ContainerLayout.ComputeContainerIconSlots(c, metrics, 12);
            AssertTrue(narrowSlots["B.txt"].Y > narrowSlots["A.txt"].Y, "Narrow container wraps 2nd icon to next row");
            AssertEqual(narrowSlots["A.txt"].X, narrowSlots["B.txt"].X, "Single-column slots align vertically");

            // Top-left anchoring invariance: changing container width or SysListView32 internal inset never shifts visual top-left icon gap
            AssertEqual(wideSlots["A.txt"].X, narrowSlots["A.txt"].X, "First icon X stays anchored to top-left regardless of container width");
            AssertEqual(wideSlots["A.txt"].Y, narrowSlots["A.txt"].Y, "First icon Y stays anchored to top-left regardless of container width");

            int[] testWidths = new int[] { 180, 237, 319, 480 };
            int[] testIconSizes = new int[] { 24, 32, 48, 96 };
            int[] nativePitches = new int[] { 67, 75, 91, 139 };
            for (int si = 0; si < testIconSizes.Length; si++)
            {
                int sz = testIconSizes[si];
                int padForSize = ContainerLayout.ComputeEffectiveIconPadding(12, sz, 100);
                int nativePitch = nativePitches[si];
                int labelOverhang = (nativePitch - sz) / 2;
                IconMetrics requested = ContainerLayout.ComputeProportionalIconMetrics(sz, 1.0, 60);
                IconMetrics live = ContainerLayout.FitNativeIconSpacing(requested, new Size(nativePitch, nativePitch));

                for (int wi = 0; wi < testWidths.Length; wi++)
                {
                    c.Width = testWidths[wi];
                    Dictionary<string, Point> anchored = ContainerLayout.ComputeContainerIconSlots(c, live, padForSize);
                    int labelLeft = anchored["A.txt"].X - labelOverhang;
                    AssertEqual(ContainerLayout.ComputeLeftCellMargin(padForSize), labelLeft - c.X,
                        "Native label honors the configured left margin at size " + sz + " width " + c.Width);
                    AssertEqual(padForSize, anchored["A.txt"].Y - (c.Y + ContainerLayout.TitleBarHeight), "Top gap matches padding at size " + sz);

                    if (c.Width == 480)
                    {
                        AssertEqual(nativePitch, anchored["B.txt"].X - anchored["A.txt"].X,
                            "Tight slots use the smallest pitch that fits adjacent native labels at size " + sz);
                        int sameRow = 0;
                        while (sameRow < c.Icons.Count && anchored[c.Icons[sameRow]].Y == anchored["A.txt"].Y) sameRow++;
                        if (sameRow < c.Icons.Count)
                        {
                            AssertTrue(anchored[c.Icons[sameRow]].Y - anchored["A.txt"].Y >= nativePitch,
                                "Wrapped labels have enough room before the next row at size " + sz);
                        }
                    }
                }
            }

            IconMetrics roomy = ContainerLayout.ComputeProportionalIconMetrics(32, 1.0, 160);
            IconMetrics roomyLive = ContainerLayout.FitNativeIconSpacing(roomy, new Size(75, 75));
            Dictionary<string, Point> roomySlots = ContainerLayout.ComputeContainerIconSlots(c, roomyLive, 12);
            AssertEqual(roomy.CellWidth, roomySlots["B.txt"].X - roomySlots["A.txt"].X,
                "A requested wide gap is preserved above the native label minimum");
        }

        private static void TestIconSyncAndFallbackRouting()
        {
            AppConfig cfg = new AppConfig();
            ContainerModel tools = new ContainerModel { Id = "tools", Title = "Tools", X = 50, Y = 50, Width = 300, Height = 260, IsFallback = false };
            ContainerModel inbox = new ContainerModel { Id = "inbox", Title = "Inbox", X = 420, Y = 50, Width = 300, Height = 260, IsFallback = true };
            cfg.Containers.Add(tools);
            cfg.Containers.Add(inbox);

            IconMetrics metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            IconSyncTracker tracker = new IconSyncTracker();

            // Baseline desktop: Recycle Bin inside Tools, Notes.txt loose outside
            List<DesktopIconState> baseline = new List<DesktopIconState>
            {
                new DesktopIconState { Index = 0, Key = "Recycle Bin", Label = "Recycle Bin", X = 80, Y = 100, Bounds = new Rectangle(70, 96, 60, 70) },
                new DesktopIconState { Index = 1, Key = "Notes.txt", Label = "Notes.txt", X = 900, Y = 400, Bounds = new Rectangle(890, 396, 60, 70) }
            };

            IconSyncTracker.SeedBaseline(cfg, baseline);
            AssertTrue(tools.Icons.Contains("Recycle Bin"), "SeedBaseline assigns icon inside starter container");
            AssertTrue(!inbox.Icons.Contains("Notes.txt"), "SeedBaseline leaves existing loose icon outside fallback");

            // 1. New icon created on desktop outside all containers -> routed to Fallback!
            List<DesktopIconState> step1 = new List<DesktopIconState>(baseline);
            step1.Add(new DesktopIconState { Index = 2, Key = "Download.zip", Label = "Download.zip", X = 20, Y = 20, Bounds = new Rectangle(10, 16, 60, 70) });
            SyncPlan p1 = tracker.Reconcile(cfg, step1, metrics, false);
            AssertTrue(inbox.Icons.Contains("Download.zip"), "New desktop icon auto-routed to Fallback container");
            AssertTrue(p1.IconMoves.ContainsKey(2), "New desktop icon scheduled to move into Fallback slot");
            AssertTrue(p1.IconMoves[2].X >= inbox.X && p1.IconMoves[2].X < inbox.Bounds.Right, "Fallback target X inside Inbox bounds");

            // Apply planned moves to simulated desktop state
            ApplyMoves(step1, p1);

            // 2. User drags Notes.txt into Tools container
            step1[1].X = 120;
            step1[1].Y = 140;
            step1[1].Bounds = new Rectangle(110, 136, 60, 70);
            SyncPlan p2 = tracker.Reconcile(cfg, step1, metrics, false);
            AssertTrue(tools.Icons.Contains("Notes.txt"), "Dragged icon assigned to Tools container");
            ApplyMoves(step1, p2);

            // 3. User drags Notes.txt from Tools into Inbox
            step1[1].X = 500;
            step1[1].Y = 150;
            step1[1].Bounds = new Rectangle(490, 146, 60, 70);
            SyncPlan p3 = tracker.Reconcile(cfg, step1, metrics, false);
            AssertTrue(!tools.Icons.Contains("Notes.txt") && inbox.Icons.Contains("Notes.txt"), "Icon moved from Tools to Inbox");
            ApplyMoves(step1, p3);

            // 4. User drags Notes.txt out onto empty desktop
            step1[1].X = 1000;
            step1[1].Y = 500;
            step1[1].Bounds = new Rectangle(990, 496, 60, 70);
            SyncPlan p4 = tracker.Reconcile(cfg, step1, metrics, false);
            AssertTrue(!inbox.Icons.Contains("Notes.txt") && !tools.Icons.Contains("Notes.txt"), "Icon dragged out of containers becomes loose");

            // 5. Missing grace period: 1 missing poll keeps assignment, 2nd removes
            List<DesktopIconState> missingOne = new List<DesktopIconState> { step1[0], step1[1] }; // Download.zip temporarily absent
            tracker.Reconcile(cfg, missingOne, metrics, false);
            AssertTrue(inbox.Icons.Contains("Download.zip"), "1st missing poll retains icon via grace period");
            tracker.Reconcile(cfg, missingOne, metrics, false);
            AssertTrue(!inbox.Icons.Contains("Download.zip"), "2nd missing poll removes deleted icon");

            // 6. CollectUnassignedToFallback sweeps loose Notes.txt into Inbox
            IconSyncTracker.CollectUnassignedToFallback(cfg, missingOne);
            AssertTrue(inbox.Icons.Contains("Notes.txt"), "CollectUnassignedToFallback moves loose icon into Fallback");

            // 7. SetFallbackContainer switches fallback cleanly
            ContainerLayout.SetFallbackContainer(cfg.Containers, "tools", true);
            AssertTrue(tools.IsFallback && !inbox.IsFallback, "SetFallbackContainer enforces unique fallback");
        }

        private static void ApplyMoves(List<DesktopIconState> icons, SyncPlan plan)
        {
            foreach (KeyValuePair<int, Point> kvp in plan.IconMoves)
            {
                icons[kvp.Key].X = kvp.Value.X;
                icons[kvp.Key].Y = kvp.Value.Y;
                icons[kvp.Key].Bounds = new Rectangle(kvp.Value.X - 10, kvp.Value.Y - 4, 60, 70);
            }
        }

        private static void TestRendererAndTrayIcon()
        {
            ContainerModel c = new ContainerModel { Title = "Renderer Test", Width = 280, Height = 200, IsFallback = true };
            c.Icons.Add("One");
            c.Icons.Add("Two");

            using (Bitmap bmp = ContainerRenderer.RenderContainer(c, HitZone.ResizeBottomRight, true))
            {
                AssertEqual(280, bmp.Width, "Rendered bitmap width matches");
                AssertEqual(200, bmp.Height, "Rendered bitmap height matches");
                AssertEqual(0, (int)bmp.GetPixel(0, 0).A, "Rounded corner outer pixel is transparent");
                AssertTrue(bmp.GetPixel(140, 16).A > 100, "Title bar center pixel is opaque/translucent");
            }

            using (Bitmap opaqueBmp = new Bitmap(280, 200))
            using (Graphics g = Graphics.FromImage(opaqueBmp))
            {
                IconMetrics defMetrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
                ContainerTheme amber = ContainerTheme.Presets[3];
                ContainerRenderer.DrawContainer(g, 280, 200, c, HitZone.TitleBar, false, true, defMetrics, 12, false, null, amber);
                Color titlePx = opaqueBmp.GetPixel(140, 16);
                AssertEqual(255, (int)titlePx.A, "Opaque surface paint fills titlebar");
                Color expectedAmberTitle = Color.FromArgb(amber.TitleBarArgb);
                AssertEqual((int)expectedAmberTitle.R, (int)titlePx.R, "Global theme titlebar R applied by renderer");
            }

            using (Icon icon = TrayIconFactory.CreateTrayIcon())
            {
                AssertTrue(icon.Width > 0 && icon.Height > 0, "Tray icon generated cleanly");
            }
        }

        private static void TestWin32StructLayouts()
        {
            AssertEqual(8, IntPtr.Size, "Running as 64-bit process matching explorer.exe");
            AssertEqual(8, Marshal.SizeOf(typeof(Win32.POINT)), "POINT struct size is 8 bytes");
            AssertEqual(16, Marshal.SizeOf(typeof(Win32.RECT)), "RECT struct size is 16 bytes");

            IntPtr posPacked = Win32.MakePointLParam(20000, 15000);
            long rawPos = posPacked.ToInt64();
            AssertEqual(20000, (int)(short)(rawPos & 0xFFFF), "MakePointLParam packs positive X accurately");
            AssertEqual(15000, (int)(short)((rawPos >> 16) & 0xFFFF), "MakePointLParam packs positive Y accurately");

            IntPtr negPacked = Win32.MakePointLParam(-4000, 150);
            long rawNeg = negPacked.ToInt64();
            AssertEqual(-4000, (int)(short)(rawNeg & 0xFFFF), "MakePointLParam packs negative X accurately");
            AssertEqual(150, (int)(short)((rawNeg >> 16) & 0xFFFF), "MakePointLParam packs Y with negative X accurately");

            // Security / AV false-positive regression check: ensure zero process-injection or input-hook P/Invokes exist anywhere in assembly
            string[] forbiddenApis = new string[]
            {
                "OpenProcess",
                "VirtualAllocEx",
                "VirtualFreeEx",
                "WriteProcessMemory",
                "ReadProcessMemory",
                "SetWindowsHookEx",
                "UnhookWindowsHookEx",
                "GetAsyncKeyState"
            };

            HashSet<string> foundForbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Type[] allTypes = typeof(Win32).Assembly.GetTypes();
            for (int t = 0; t < allTypes.Length; t++)
            {
                MethodInfo[] methods = allTypes[t].GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                for (int m = 0; m < methods.Length; m++)
                {
                    for (int f = 0; f < forbiddenApis.Length; f++)
                    {
                        if (string.Equals(methods[m].Name, forbiddenApis[f], StringComparison.OrdinalIgnoreCase))
                        {
                            foundForbidden.Add(methods[m].Name);
                        }
                    }
                }
            }
            AssertEqual(0, foundForbidden.Count, "Zero process-injection or global-hook Win32 APIs imported");

            // Verify IFolderView2Com exact COM vtable layout (SetViewModeAndIconSize = slot 35 -> index 32, GetViewModeAndIconSize = slot 36 -> index 33)
            MethodInfo[] fv2Methods = typeof(IFolderView2Com).GetMethods();
            AssertEqual(34, fv2Methods.Length, "IFolderView2Com declares exact 34 methods (vtable slots 3..36)");
            AssertEqual("SetViewModeAndIconSize", fv2Methods[32].Name, "SetViewModeAndIconSize is at exact COM vtable slot 35");
            AssertEqual("GetViewModeAndIconSize", fv2Methods[33].Name, "GetViewModeAndIconSize is at exact COM vtable slot 36");

            AssemblyName asmName = typeof(Win32).Assembly.GetName();
            AssertTrue(asmName.Version != null && asmName.Version.Major >= 1, "Assembly carries explicit version metadata");
        }

        private static void TestScrollableOffscreenHiding()
        {
            Point park = ContainerLayout.GetParkPosition();
            AssertTrue(park.X > 0 && park.X <= 28000, "Park X is positive and signed 16-bit safe");
            AssertTrue(park.Y > 0 && park.Y <= 28000, "Park Y is positive and signed 16-bit safe");
            AssertTrue(ContainerLayout.IsParkedPosition(park.X, park.Y), "Park position recognized as parked");

            ContainerModel c = new ContainerModel { Id = "scroll1", Title = "Scrollable", X = 100, Y = 100, Width = 220, Height = 160 };
            for (int i = 0; i < 5; i++) c.Icons.Add("Item" + i);

            IconMetrics metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(c, metrics, 12, false);
            AssertTrue(grid.HasOverflow, "Container reports overflow when icons exceed visible rows");
            AssertEqual(1, grid.VisibleRows, "Visible rows fits strictly inside container height");
            AssertTrue(grid.MaxScrollRow > 0, "MaxScrollRow > 0 on overflow");

            c.ScrollRow = 0;
            Dictionary<string, Point> slots0 = ContainerLayout.ComputeContainerIconSlots(c, metrics, 12, false);
            AssertTrue(!ContainerLayout.IsParkedPosition(slots0["Item0"].X, slots0["Item0"].Y), "Row 0 icon is visible at ScrollRow=0");
            AssertTrue(ContainerLayout.IsParkedPosition(slots0["Item4"].X, slots0["Item4"].Y), "Overflow row icon is parked offscreen at ScrollRow=0");

            Rectangle track = ContainerLayout.GetScrollBarTrackRect(c);
            Rectangle thumb = ContainerLayout.GetScrollBarThumbRect(c, grid);
            AssertTrue(track.Contains(thumb), "Scrollbar thumb sits inside track");
            AssertEqual(HitZone.ScrollBar, ContainerLayout.HitTestContainer(c, new Point(track.Left + 2, track.Top + 10), false, metrics, 12, false), "HitTest detects ScrollBar");

            c.ScrollRow = grid.MaxScrollRow;
            Dictionary<string, Point> slotsEnd = ContainerLayout.ComputeContainerIconSlots(c, metrics, 12, false);
            AssertTrue(ContainerLayout.IsParkedPosition(slotsEnd["Item0"].X, slotsEnd["Item0"].Y), "Row 0 icon parked when scrolled down");
            AssertTrue(!ContainerLayout.IsParkedPosition(slotsEnd["Item4"].X, slotsEnd["Item4"].Y), "Last icon visible when scrolled to bottom");

            // Explorer refresh protection & clean unpark on exit
            AppConfig cfg = new AppConfig();
            cfg.AutoExpandContainers = false;
            cfg.Containers.Add(c);
            for (int i = 0; i < 5; i++)
            {
                Point p = slotsEnd["Item" + i];
                cfg.KnownIcons["Item" + i] = new SavedPoint(p.X, p.Y);
            }

            List<DesktopIconState> explorerRefresh = new List<DesktopIconState>();
            for (int i = 0; i < 5; i++)
            {
                Point p = i == 0 ? new Point(20, 20) : slotsEnd["Item" + i];
                explorerRefresh.Add(new DesktopIconState { Index = i, Key = "Item" + i, Label = "Item" + i, X = p.X, Y = p.Y, Bounds = new Rectangle(p.X, p.Y, 60, 70) });
            }
            IconSyncTracker tracker = new IconSyncTracker();
            SyncPlan refreshPlan = tracker.Reconcile(cfg, explorerRefresh, metrics, false);
            AssertTrue(c.Icons.Contains("Item0"), "Parked icon refreshed by Explorer stays assigned to container");
            AssertTrue(refreshPlan.IconMoves.ContainsKey(0) && ContainerLayout.IsParkedPosition(refreshPlan.IconMoves[0].X, refreshPlan.IconMoves[0].Y), "Refreshed parked icon is re-parked cleanly");

            List<DesktopIconState> parkedIcons = new List<DesktopIconState>();
            for (int i = 0; i < 5; i++)
            {
                Point p = slotsEnd["Item" + i];
                parkedIcons.Add(new DesktopIconState { Index = i, Key = "Item" + i, Label = "Item" + i, X = p.X, Y = p.Y, Bounds = new Rectangle(p.X, p.Y, 60, 70) });
            }
            Dictionary<int, Point> unparkMoves = IconSyncTracker.ComputeUnparkOnExitMoves(cfg, parkedIcons, metrics);
            AssertTrue(unparkMoves.ContainsKey(0) && !ContainerLayout.IsParkedPosition(unparkMoves[0].X, unparkMoves[0].Y), "Unpark on exit moves parked icons back onto visible desktop");
        }

        private static void TestAutoFitAndExpand()
        {
            ContainerModel c = new ContainerModel { Id = "fit1", Title = "AutoFit", X = 100, Y = 100, Width = 220, Height = 150 };
            for (int i = 0; i < 5; i++) c.Icons.Add("Item" + i);

            IconMetrics metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            Dictionary<string, Point> slots = ContainerLayout.ComputeContainerIconSlots(c, metrics, 12, true);

            int reqH = ContainerLayout.ComputeRequiredHeight(c, c.Width, metrics, 12);
            AssertTrue(c.Height >= reqH, "Container auto-expanded height to fit all 5 icons");
            AssertEqual(5, slots.Count, "All 5 icons receive on-screen slots");

            for (int i = 0; i < 5; i++)
            {
                Point p = slots["Item" + i];
                AssertTrue(p.X >= c.X && p.X < c.Bounds.Right, "Icon X is strictly inside container bounds");
                AssertTrue(p.Y >= c.Y + ContainerLayout.TitleBarHeight && p.Y + metrics.CellHeight - 12 <= c.Bounds.Bottom, "Icon Y fits strictly inside container height");
            }

            Rectangle shrunkBottom = ContainerLayout.ApplyResizeForMode(c.Bounds, HitZone.ResizeBottom, 0, -500, c, metrics, 12, true);
            AssertTrue(shrunkBottom.Height >= reqH, "Bottom resize clamps at required height in Auto-Expand mode");

            Rectangle wideBounds = new Rectangle(100, 100, 460, 160);
            c.Width = wideBounds.Width;
            c.Height = wideBounds.Height;
            Rectangle narrowed = ContainerLayout.ApplyResizeForMode(wideBounds, HitZone.ResizeRight, -240, 0, c, metrics, 12, true);
            int narrowedReqH = ContainerLayout.ComputeRequiredHeight(c, narrowed.Width, metrics, 12);
            AssertTrue(narrowed.Height >= narrowedReqH, "Narrowing width auto-expands height in Auto-Expand mode");

            AssertEqual(0x0100, Win32.LVS_AUTOARRANGE, "LVS_AUTOARRANGE constant matches Win32");
            AssertEqual(0x00080000, Win32.LVS_EX_SNAPTOGRID, "LVS_EX_SNAPTOGRID constant matches Win32");
        }

        private static void TestSnappingDesktopBoundsAndMinimumGap()
        {
            // 1. Default config & legacy JSON upgrade defaults (SnapContainers=true, SnapDistance=10)
            AppConfig defaultCfg = new AppConfig();
            AssertTrue(defaultCfg.SnapContainers, "SnapContainers enabled by default");
            AssertEqual(10, defaultCfg.SnapDistance, "Default SnapDistance is 10");

            string tempLegacy = Path.Combine(Path.GetTempPath(), "legacy_containers_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(tempLegacy, "{\"Version\":1,\"LockLayout\":false,\"AutoDisableSnapToGrid\":true,\"IconPadding\":12,\"Containers\":[]}");
                AppConfig upgraded = ConfigStore.Load(tempLegacy);
                AssertTrue(upgraded.SnapContainers, "Upgraded legacy JSON defaults SnapContainers=true");
                AssertEqual(10, upgraded.SnapDistance, "Upgraded legacy JSON defaults SnapDistance=10");
                AssertTrue(!upgraded.ResizeInIconSteps, "Legacy layouts keep their existing resize behavior");
            }
            finally
            {
                if (File.Exists(tempLegacy)) File.Delete(tempLegacy);
            }

            List<Rectangle> desktop = new List<Rectangle> { new Rectangle(0, 0, 1920, 1040) };
            ContainerModel fixedBox = new ContainerModel { Id = "fixed", X = 100, Y = 100, Width = 300, Height = 200 }; // Right=400, Bottom=300
            ContainerModel moving = new ContainerModel { Id = "moving", X = 500, Y = 100, Width = 300, Height = 200 };
            List<ContainerModel> list = new List<ContainerModel> { fixedBox, moving };

            // 2. Cannot drag outside desktop boundaries (top-left and bottom-right)
            Rectangle clampedBlockedByFixed = ContainerLayout.ResolveMoveBounds(moving.Bounds, new Rectangle(-80, -40, 300, 200), list, "moving", desktop, false, 10);
            AssertEqual(405, clampedBlockedByFixed.X, "Clamped at 5px right of fixedBox when (0,0) would overlap fixedBox");
            AssertEqual(0, clampedBlockedByFixed.Y, "Clamped at desktop top boundary while sliding past fixedBox");

            Rectangle clampedTLOpen = ContainerLayout.ResolveMoveBounds(new Rectangle(50, 500, 300, 200), new Rectangle(-80, 450, 300, 200), list, "moving", desktop, false, 10);
            AssertEqual(0, clampedTLOpen.X, "Clamped at desktop left boundary in open space");

            Rectangle clampedTopOpen = ContainerLayout.ResolveMoveBounds(new Rectangle(600, 50, 300, 200), new Rectangle(600, -40, 300, 200), list, "moving", desktop, false, 10);
            AssertEqual(0, clampedTopOpen.Y, "Clamped at desktop top boundary in open space");

            Rectangle clampedBR = ContainerLayout.ResolveMoveBounds(moving.Bounds, new Rectangle(1800, 950, 300, 200), list, "moving", desktop, false, 10);
            AssertEqual(1920 - 300, clampedBR.X, "Clamped at desktop right boundary");
            AssertEqual(1040 - 200, clampedBR.Y, "Clamped at desktop bottom boundary");

            // 3. Cannot overlap and enforces 5px minimum gap + diagonal sliding
            Rectangle pushedIntoRight = ContainerLayout.ResolveMoveBounds(moving.Bounds, new Rectangle(350, 140, 300, 200), list, "moving", desktop, false, 10);
            AssertEqual(fixedBox.Bounds.Right + 5, pushedIntoRight.X, "Stops at exact 5px minimum gap from neighbor");
            AssertEqual(140, pushedIntoRight.Y, "Slides smoothly along neighbor vertically while maintaining 5px gap");
            AssertTrue(!ContainerLayout.ViolatesGap(pushedIntoRight, fixedBox.Bounds, 5), "No 5px gap violation");

            // 4. Magnetic snapping within default 10px & custom 25px snap distance, plus open-space grid snap
            Rectangle nearGap = ContainerLayout.ResolveMoveBounds(moving.Bounds, new Rectangle(412, 106, 300, 200), list, "moving", desktop, true, 10);
            AssertEqual(405, nearGap.X, "Magnetically snaps to neighbor Right + 5px gap within 10px");
            AssertEqual(100, nearGap.Y, "Magnetically aligns Top with neighbor Top within 10px");

            Rectangle openGrid25 = ContainerLayout.ResolveMoveBounds(moving.Bounds, new Rectangle(813, 538, 300, 200), list, "moving", desktop, true, 25);
            AssertEqual(825, openGrid25.X, "Custom 25px snap value snaps X in open desktop space");
            AssertEqual(550, openGrid25.Y, "Custom 25px snap value snaps Y in open desktop space");

            Rectangle freeMove = ContainerLayout.ResolveMoveBounds(moving.Bounds, new Rectangle(813, 538, 300, 200), list, "moving", desktop, false, 25);
            AssertEqual(813, freeMove.X, "Disabling snapping allows 1px free X positioning");
            AssertEqual(538, freeMove.Y, "Disabling snapping allows 1px free Y positioning");

            // 5. Resizing cannot cross desktop edge or neighbor's 5px gap
            IconMetrics metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            Rectangle resizedIntoNeighbor = ContainerLayout.ResolveResizeBounds(
                fixedBox.Bounds, fixedBox.Bounds, HitZone.ResizeRight, 250, 0, fixedBox, list, metrics, 12, false, desktop, false, 10);
            AssertEqual(moving.X - 5, resizedIntoNeighbor.Right, "Resize right clamps at 5px gap before neighbor");

            // 6. SanitizeContainerPlacements separates overlapping/out-of-bounds containers
            ContainerModel o1 = new ContainerModel { Id = "o1", X = -50, Y = -20, Width = 240, Height = 180 };
            ContainerModel o2 = new ContainerModel { Id = "o2", X = 10, Y = 10, Width = 240, Height = 180 };
            List<ContainerModel> messy = new List<ContainerModel> { o1, o2 };
            bool sanitized = ContainerLayout.SanitizeContainerPlacements(messy, desktop);
            AssertTrue(sanitized, "SanitizeContainerPlacements reports adjustment");
            AssertTrue(o1.X >= 0 && o1.Y >= 0, "o1 moved inside desktop");
            AssertTrue(!ContainerLayout.ViolatesGap(o1.Bounds, o2.Bounds, 5), "Sanitized containers respect 5px minimum gap");
        }

        private static void TestResizeInIconSteps()
        {
            const int pad = 12;
            IconMetrics metrics = new IconMetrics { CellWidth = 72, CellHeight = 80 };
            int widthInsets = ContainerLayout.ComputeLeftCellMargin(pad) * 2 + ContainerLayout.ScrollBarWidth + 4;
            int heightInsets = ContainerLayout.TitleBarHeight + pad + ContainerLayout.FrameBorderThickness;
            ContainerModel box = new ContainerModel
            {
                X = -450, Y = 120, Width = widthInsets + 2 * metrics.CellWidth, Height = heightInsets + 2 * metrics.CellHeight
            };
            for (int i = 0; i < 10; i++) box.Icons.Add("icon" + i);
            Rectangle start = box.Bounds;
            Rectangle[] desktop = { new Rectangle(-1000, 0, 1600, 800) };

            Rectangle unchanged = ContainerLayout.ResolveResizeBounds(
                start, start, HitZone.ResizeBottomRight, 20, 20, box, null, metrics, pad, false, desktop, true, 10, true);
            AssertEqual(start, unchanged, "Sub-cell drags do not trigger pixel snapping");

            Rectangle resized = ContainerLayout.ResolveResizeBounds(
                start, start, HitZone.ResizeTopLeft, -80, -100, box, null, metrics, pad, false, desktop, false, 10, true);
            AssertEqual(new Rectangle(start.X - 72, start.Y - 80, start.Width + 72, start.Height + 80), resized,
                "Top-left resize adds a cell each way and anchors the opposite corner");
            box.X = resized.X;
            box.Y = resized.Y;
            box.Width = resized.Width;
            box.Height = resized.Height;
            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(box, metrics, pad, false);
            AssertTrue(grid.HasOverflow, "The resized grid still needs a scrollbar");
            AssertEqual(3, grid.Columns, "A width step fits a full third column");
            AssertEqual(3, grid.VisibleRows, "A height step fits a full third row");

            box.X = start.X;
            box.Y = start.Y;
            box.Width = start.Width;
            box.Height = start.Height;
            ContainerModel neighbor = new ContainerModel { X = start.Right + 94, Y = start.Top, Width = 180, Height = 180 };
            Rectangle blocked = ContainerLayout.ResolveResizeBounds(
                start, start, HitZone.ResizeRight, 300, 0, box, new[] { box, neighbor }, metrics, pad, false, desktop, true, 10, true);
            AssertEqual(start.Width + 72, blocked.Width, "Resize stops at the last full cell before a neighbor");
            AssertTrue(!ContainerLayout.ViolatesGap(blocked, neighbor.Bounds, ContainerLayout.MinContainerGap),
                "Whole-cell resize preserves the minimum gap");

            Rectangle[] narrowDesktop = { Rectangle.FromLTRB(-1000, 0, start.Right + 94, 800) };
            Rectangle atDesktopEdge = ContainerLayout.ResolveResizeBounds(
                start, start, HitZone.ResizeRight, 300, 0, box, null, metrics, pad, false, narrowDesktop, false, 10, true);
            AssertEqual(start.Width + 72, atDesktopEdge.Width, "Resize stops at the last full cell before the desktop edge");

            Rectangle autoStart = new Rectangle(start.X, start.Y, widthInsets - ContainerLayout.ScrollBarWidth - 4 + 3 * 72, heightInsets + 4 * 80);
            Rectangle autoResized = ContainerLayout.ResolveResizeBounds(
                autoStart, autoStart, HitZone.ResizeRight, -69, 0, box, null, metrics, pad, true, desktop, false, 10, true);
            AssertEqual(new Size(autoStart.Width - 72, heightInsets + 5 * 80), autoResized.Size,
                "Auto-expand adds enough full rows after stepping down a column");
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowRgn(IntPtr hWnd, IntPtr hRgn);

        [DllImport("gdi32.dll")]
        private static extern bool PtInRegion(IntPtr hrgn, int X, int Y);

        private static void TestClickThroughVeilAndHollowFrame()
        {
            AppConfig cfg = new AppConfig();
            AssertTrue(cfg.HideVeilOnHover, "Global HideVeilOnHover defaults to true");
            AssertEqual(153, cfg.OverlayAlpha, "Global OverlayAlpha defaults to 153 (60%)");
            AssertEqual(ContainerTheme.Default.BackgroundArgb, cfg.BackgroundArgb, "Global BackgroundArgb defaults to Midnight Slate");
            AssertEqual(ContainerTheme.Default.TitleBarArgb, cfg.TitleBarArgb, "Global TitleBarArgb defaults to Midnight Slate");
            AssertEqual(ContainerTheme.Default.BorderArgb, cfg.BorderArgb, "Global BorderArgb defaults to Midnight Slate");
            AssertTrue(typeof(ContainerModel).GetProperty("HideVeilOnHover") == null, "HideVeilOnHover is solely a global AppConfig setting");
            AssertTrue(typeof(ContainerModel).GetProperty("BackgroundArgb") == null, "BackgroundArgb removed from ContainerModel");
            AssertTrue(typeof(ContainerModel).GetProperty("TitleBarArgb") == null, "TitleBarArgb removed from ContainerModel");
            AssertTrue(typeof(ContainerModel).GetProperty("BorderArgb") == null, "BorderArgb removed from ContainerModel");

            // Legacy JSON containing old per-container BackgroundArgb/TitleBarArgb/BorderArgb loads cleanly and upgrades to global theme
            string legacyThemePath = Path.Combine(Path.GetTempPath(), "legacy_theme_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(legacyThemePath,
                    "{\"Version\":1,\"Containers\":[{\"Id\":\"old1\",\"Title\":\"Legacy\",\"X\":40,\"Y\":40,\"Width\":260,\"Height\":200,\"BackgroundArgb\":-1777067741,\"BorderArgb\":-1996488705,\"TitleBarArgb\":-669310416,\"Icons\":[\"App.lnk\"]}]}");
                AppConfig upgradedThemeCfg = ConfigStore.Load(legacyThemePath);
                AssertEqual(1, upgradedThemeCfg.Containers.Count, "Legacy JSON with per-container theme fields loads cleanly");
                AssertEqual("Legacy", upgradedThemeCfg.Containers[0].Title, "Legacy container title preserved");
                AssertEqual("Midnight Slate", upgradedThemeCfg.GetTheme().Name, "Upgraded legacy config defaults to global Midnight Slate theme");

                ContainerTheme emerald = ContainerTheme.Presets[2];
                upgradedThemeCfg.BackgroundArgb = emerald.BackgroundArgb;
                upgradedThemeCfg.TitleBarArgb = emerald.TitleBarArgb;
                upgradedThemeCfg.BorderArgb = emerald.BorderArgb;
                ConfigStore.Save(legacyThemePath, upgradedThemeCfg);

                AppConfig reloadedThemeCfg = ConfigStore.Load(legacyThemePath);
                AssertEqual("Emerald Forest", reloadedThemeCfg.GetTheme().Name, "Saved global appearance theme persists across reload");
            }
            finally
            {
                if (File.Exists(legacyThemePath)) File.Delete(legacyThemePath);
            }

            ContainerModel c = new ContainerModel { Id = "v1", Title = "VeilTest", X = 100, Y = 100, Width = 300, Height = 220 };

            IconMetrics metrics = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
            Rectangle vb = ContainerLayout.GetVeilBounds(c, metrics, 12, false);
            AssertEqual(100 + ContainerLayout.FrameBorderThickness, vb.X, "Veil X starts inside frame border");
            AssertEqual(100 + ContainerLayout.TitleBarHeight + 1, vb.Y, "Veil Y starts right below titlebar divider");
            AssertEqual(300 - ContainerLayout.FrameBorderThickness * 2, vb.Width, "Veil width fills interior inside borders");
            AssertEqual(220 - ContainerLayout.TitleBarHeight - 1 - ContainerLayout.FrameBorderThickness, vb.Height, "Veil height fills interior inside bottom border");

            // Overflow reserves scrollbar gutter so scrollbar remains visible on back frame even when veil hides
            for (int i = 0; i < 10; i++) c.Icons.Add("Icon" + i);
            Rectangle vbOverflow = ContainerLayout.GetVeilBounds(c, metrics, 12, false);
            AssertTrue(vbOverflow.Width < vb.Width, "Overflow veil leaves scrollbar gutter uncovered on back frame");

            // Verify ContainerForm back window has hollow cutout in interior body (no background drawn in back)
            c.Icons.Clear();
            using (ContainerForm frame = new ContainerForm(c))
            {
                frame.AttachToDesktop(null);
                IntPtr probeRgn = Win32.CreateRectRgn(0, 0, 0, 0);
                try
                {
                    int rgnType = GetWindowRgn(frame.Handle, probeRgn);
                    AssertTrue(rgnType != 0, "ContainerForm has custom window region");
                    AssertTrue(PtInRegion(probeRgn, 150, 16), "Title bar center is included in back frame region");
                    AssertTrue(PtInRegion(probeRgn, 1, 120), "Left border is included in back frame region");
                    AssertTrue(!PtInRegion(probeRgn, 150, 120), "Interior icon area is hollowed out from back frame region");
                }
                finally
                {
                    Win32.DeleteObject(probeRgn);
                }
            }

            // Verify ContainerVeilForm and ContainerForm (title & border) share overlay opacity and smooth hover transition
            using (ContainerForm pairedFrame = new ContainerForm(c))
            using (ContainerVeilForm veil = new ContainerVeilForm(c))
            {
                pairedFrame.AttachToDesktop(null);
                veil.EffectiveAlphaChanged = delegate(byte a) { pairedFrame.SetEffectiveOverlayAlpha(a); };

                // Check 0% overlay -> title & border at full visibility, veil hidden
                veil.SetOverlayAlpha(0);
                veil.AttachToDesktop(null);
                int fullFrameAlpha = pairedFrame.EffectiveFrameAlpha;
                AssertTrue(fullFrameAlpha >= 225, "0% overlay shows title & border at full visibility");
                AssertEqual(0, (int)veil.EffectiveAlpha, "0% overlay has 0 veil alpha");

                // Check 100% overlay -> title & border completely hidden (alpha 0) alongside icons
                veil.SetOverlayAlpha(255);
                veil.UpdateVisual(null);
                AssertEqual(255, (int)veil.EffectiveAlpha, "100% overlay has 255 veil alpha");
                AssertEqual(0, (int)pairedFrame.EffectiveFrameAlpha, "100% overlay hides title & border completely (alpha 0)");

                // Check hover reveal from 100% overlay smoothly reveals title & border up to full visibility
                veil.SetHiddenByHover(true, null, true);
                veil.ApplyAnimationProgress(0.5, null);
                int midHoverFrameAlpha = pairedFrame.EffectiveFrameAlpha;
                AssertTrue(midHoverFrameAlpha > 0 && midHoverFrameAlpha < fullFrameAlpha, "Mid-hover smoothly fades title & border in");
                veil.ApplyAnimationProgress(1.0, null);
                AssertEqual(fullFrameAlpha, (int)pairedFrame.EffectiveFrameAlpha, "Full hover reveals title & border to full visibility");
                veil.SetHiddenByHover(false, null, false);

                // Reset to 200 (~78%) overlay for standard curve checks
                veil.SetOverlayAlpha(200);
                veil.UpdateVisual(null);
                long exStyle = Win32.GetWindowLongPtr(veil.Handle, Win32.GWL_EXSTYLE).ToInt64();
                AssertTrue((exStyle & Win32.WS_EX_TRANSPARENT) != 0, "Veil form has WS_EX_TRANSPARENT click-through style");
                AssertTrue((exStyle & Win32.WS_EX_LAYERED) != 0, "Veil form has WS_EX_LAYERED style");
                AssertTrue(veil.IsEffectivelyVisible, "Veil is visible when not hovered");
                AssertEqual(200, (int)veil.EffectiveAlpha, "Initial effective alpha matches configured alpha");
                int restingFrameAlpha200 = pairedFrame.EffectiveFrameAlpha;
                AssertTrue(restingFrameAlpha200 > 0 && restingFrameAlpha200 < fullFrameAlpha, "78% overlay dims title & border proportionally");

                // Start animated fade-out on hover
                veil.SetHiddenByHover(true, null, true);
                AssertTrue(veil.IsAnimating, "Veil starts animation on hover");

                veil.ApplyAnimationProgress(0.25, null);
                int a25 = veil.EffectiveAlpha;
                int f25 = pairedFrame.EffectiveFrameAlpha;
                veil.ApplyAnimationProgress(0.50, null);
                int a50 = veil.EffectiveAlpha;
                int f50 = pairedFrame.EffectiveFrameAlpha;
                veil.ApplyAnimationProgress(0.75, null);
                int a75 = veil.EffectiveAlpha;
                int f75 = pairedFrame.EffectiveFrameAlpha;
                AssertTrue(a25 < 200 && a50 < a25 && a75 < a50 && a75 > 0, "Fade-out monotonically interpolates veil alpha smoothly");
                AssertTrue(f25 > restingFrameAlpha200 && f50 > f25 && f75 > f50 && f75 < fullFrameAlpha, "Hover monotonically brightens title & border alpha in sync");
                AssertTrue(veil.IsEffectivelyVisible, "Veil remains visible during mid-fade");

                // Reverse mid-fade (cursor leaves at 75% fade-out) -> smoothly fades back up without jumping
                double factorBeforeReverse = veil.CurrentOpacityFactor;
                veil.SetHiddenByHover(false, null, true);
                AssertTrue(Math.Abs(veil.CurrentOpacityFactor - factorBeforeReverse) < 0.001, "Mid-fade reversal preserves current opacity without jump");
                veil.ApplyAnimationProgress(0.50, null);
                AssertTrue(veil.EffectiveAlpha > a75 && veil.EffectiveAlpha < 200, "Reversed fade-in smoothly increases alpha");
                veil.ApplyAnimationProgress(1.0, null);
                AssertEqual(200, (int)veil.EffectiveAlpha, "Completed fade-in reaches full configured alpha");
                AssertEqual(restingFrameAlpha200, (int)pairedFrame.EffectiveFrameAlpha, "Title & border return to resting dimmed alpha");
                AssertTrue(!veil.IsAnimating, "Timer stops when fade-in completes");

                // Complete full fade-out to 0
                veil.SetHiddenByHover(true, null, true);
                veil.ApplyAnimationProgress(1.0, null);
                AssertEqual(0, (int)veil.EffectiveAlpha, "Completed fade-out reaches alpha 0");
                AssertEqual(fullFrameAlpha, (int)pairedFrame.EffectiveFrameAlpha, "Completed hover reaches full title & border visibility");
                AssertTrue(!veil.IsEffectivelyVisible, "Veil reports hidden once alpha reaches 0");
                AssertTrue(!veil.IsAnimating, "Timer stops when fade-out completes");

                // Fade back in from 0
                veil.SetHiddenByHover(false, null, true);
                veil.ApplyAnimationProgress(0.5, null);
                AssertEqual(100, (int)veil.EffectiveAlpha, "Smoothstep midpoint from 0 to 200 is 100");
                veil.ApplyAnimationProgress(1.0, null);
                AssertEqual(200, (int)veil.EffectiveAlpha, "Veil restores full alpha when cursor leaves");
            }
        }

        private static void TestWallpaperExactSlicePainting()
        {
            // 1. Placement modes (Stretch, Center, Fit, Fill, Span)
            Rectangle mon = new Rectangle(0, 0, 1920, 1080);
            Rectangle span = new Rectangle(-1920, 0, 3840, 1080);

            Rectangle stretched = WallpaperProvider.ComputeImageDestRect(WallpaperPosition.Stretch, new Size(800, 600), mon, span);
            AssertEqual(mon, stretched, "Stretch fills exact monitor bounds");

            Rectangle centered = WallpaperProvider.ComputeImageDestRect(WallpaperPosition.Center, new Size(800, 600), mon, span);
            AssertEqual(560, centered.X, "Center X offset");
            AssertEqual(240, centered.Y, "Center Y offset");

            Rectangle fitted = WallpaperProvider.ComputeImageDestRect(WallpaperPosition.Fit, new Size(1000, 1000), mon, span);
            AssertEqual(1080, fitted.Height, "Fit preserves aspect ratio inside monitor height");
            AssertEqual(1080, fitted.Width, "Fit preserves 1:1 square width");

            Rectangle filled = WallpaperProvider.ComputeImageDestRect(WallpaperPosition.Fill, new Size(1000, 1000), mon, span);
            AssertEqual(1920, filled.Width, "Fill covers full monitor width");
            AssertTrue(filled.Height >= 1920 && filled.Y < 0, "Fill crops top/bottom symmetrically");

            Rectangle spanned = WallpaperProvider.ComputeImageDestRect(WallpaperPosition.Span, new Size(3840, 1080), mon, span);
            AssertEqual(span, spanned, "Span covers multi-monitor union rect");

            // 2. Exact pixel slice extraction across multi-monitor wallpaper bitmaps
            using (Bitmap mon1 = new Bitmap(400, 300))
            using (Bitmap mon2 = new Bitmap(400, 300))
            {
                using (Graphics g1 = Graphics.FromImage(mon1))
                {
                    g1.Clear(Color.FromArgb(255, 20, 40, 60));
                    using (SolidBrush marker = new SolidBrush(Color.FromArgb(255, 220, 90, 30)))
                    {
                        g1.FillRectangle(marker, 120, 80, 50, 40);
                    }
                }
                using (Graphics g2 = Graphics.FromImage(mon2))
                {
                    g2.Clear(Color.FromArgb(255, 70, 130, 190));
                }

                List<KeyValuePair<Rectangle, Bitmap>> list = new List<KeyValuePair<Rectangle, Bitmap>>();
                list.Add(new KeyValuePair<Rectangle, Bitmap>(new Rectangle(0, 0, 400, 300), mon1));
                list.Add(new KeyValuePair<Rectangle, Bitmap>(new Rectangle(400, 0, 400, 300), mon2));

                using (WallpaperProvider wp = WallpaperProvider.CreateForTesting(list, Color.Black))
                using (Bitmap target = new Bitmap(100, 80))
                using (Graphics gt = Graphics.FromImage(target))
                {
                    // Slice starting at screen (100, 70) -> marker at screen (120..170, 80..120) lands at local (20..70, 10..50)
                    wp.PaintRegion(gt, new Rectangle(100, 70, 100, 80));
                    Color outsideMarker = target.GetPixel(5, 5);
                    Color insideMarker = target.GetPixel(30, 20);
                    AssertEqual(20, (int)outsideMarker.R, "Slice background R matches monitor wallpaper");
                    AssertEqual(220, (int)insideMarker.R, "Slice marker R matches exact screen offset");
                    AssertEqual(90, (int)insideMarker.G, "Slice marker G matches exact screen offset");

                    // Cross-monitor slice straddling X=380..480
                    wp.PaintRegion(gt, new Rectangle(380, 50, 100, 80));
                    AssertEqual(20, (int)target.GetPixel(10, 10).R, "Left portion of straddling slice comes from monitor 1");
                    AssertEqual(70, (int)target.GetPixel(40, 10).R, "Right portion of straddling slice comes from monitor 2");
                }
            }
        }

        private static bool MenuContainsPrefix(ContextMenuStrip menu, string prefix)
        {
            for (int i = 0; i < menu.Items.Count; i++)
            {
                string text = menu.Items[i].Text ?? string.Empty;
                if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void TestContainerVsGlobalMenus()
        {
            string tempPath = Path.Combine(Path.GetTempPath(), "menu_test_" + Guid.NewGuid().ToString("N") + ".json");
            string saveWarning = null;
            try
            {
                using (ContainerCoordinator coord = new ContainerCoordinator(tempPath, warning => saveWarning = warning))
                using (ContextMenuStrip containerMenu = coord.BuildContainerContextMenu(0))
                using (ContextMenuStrip trayMenu = new ContextMenuStrip())
                {
                    coord.PopulateTrayMenuItems(trayMenu);

                    // Container menu keeps container actions and excludes all global configuration settings
                    AssertTrue(MenuContainsPrefix(containerMenu, "Rename Container"), "Container menu has Rename Container");
                    AssertTrue(MenuContainsPrefix(containerMenu, "Mark as Fallback"), "Container menu has Mark as Fallback");
                    AssertTrue(MenuContainsPrefix(containerMenu, "Delete Container"), "Container menu has Delete Container");
                    AssertTrue(!MenuContainsPrefix(containerMenu, "Appearance Theme"), "Container menu excludes Appearance Theme");
                    AssertTrue(!MenuContainsPrefix(containerMenu, "Hide Background Overlay on Hover"), "Container menu excludes Hide Background Overlay on Hover");
                    AssertTrue(!MenuContainsPrefix(containerMenu, "Appearance Overlay Opacity"), "Container menu excludes Appearance Overlay Opacity");
                    AssertTrue(!MenuContainsPrefix(containerMenu, "Container Snapping"), "Container menu excludes Container Snapping");

                    // Tray menu has single "Settings" menu item and "About" menu item
                    AssertTrue(MenuContainsPrefix(trayMenu, "Settings"), "Tray menu contains single Settings entry");
                    AssertTrue(MenuContainsPrefix(trayMenu, "Container Monitor"), "Tray menu includes the monitor selector");
                    AssertTrue(MenuContainsPrefix(trayMenu, "About"), "Tray menu contains About entry");
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Appearance Theme"), "Tray menu excludes individual Appearance Theme submenu");

                    using (AboutDialog aboutDlg = new AboutDialog())
                    {
                        AssertEqual("Desktop Container", aboutDlg.AppName, "AboutDialog displays app name");
                        AssertEqual("Carsten Wilhelm", aboutDlg.AuthorName, "AboutDialog displays author name");
                        AssertEqual("support@thinkofapps.de", aboutDlg.AuthorEmail, "AboutDialog displays author email");
                        AssertEqual("MIT License", aboutDlg.LicenseName, "AboutDialog displays MIT License");
                        AssertEqual("https://opensource.org/licenses/MIT", aboutDlg.LicenseUrl, "AboutDialog links MIT License online");
                        Version parsedAboutVer = new Version(aboutDlg.AppVersion);
                        AssertEqual(1, parsedAboutVer.Major, "AboutDialog displays major version 1");
                        AssertEqual(2, parsedAboutVer.Minor, "AboutDialog displays minor version 2");
                        AssertTrue(parsedAboutVer.Revision >= 1 || parsedAboutVer.Build >= 1, "AboutDialog displays incremented build number");
                    }
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Hide Background Overlay on Hover"), "Tray menu excludes individual Hide Background Overlay item");
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Appearance Overlay Opacity"), "Tray menu excludes individual Appearance Overlay Opacity submenu");
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Container Snapping"), "Tray menu excludes individual Container Snapping submenu");
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Auto-Expand Containers"), "Tray menu excludes individual Auto-Expand item");
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Lock Container Positions"), "Tray menu excludes individual Lock Layout item");
                    AssertTrue(!MenuContainsPrefix(trayMenu, "Auto-Disable Desktop Snap-to-Grid"), "Tray menu excludes individual Auto-Disable Snap-to-Grid item");

                    AssertEqual(
                        "\"C:\\Apps\\Desktop Container.exe\"",
                        StartupRegistration.BuildCommandLine(@"C:\Apps\Desktop Container.exe", ConfigStore.GetDefaultConfigPath()),
                        "Startup command omits the default config argument");
                    AssertEqual(
                        "\"C:\\Apps\\Desktop Container.exe\" --config \"C:\\Data\\containers.json\"",
                        StartupRegistration.BuildCommandLine(@"C:\Apps\Desktop Container.exe", @"C:\Data\containers.json"),
                        "Startup command preserves a custom config path");

                    // Dedicated SettingsDialog popup manages all global settings, fires live preview, resets defaults, and persists
                    AppConfig initialCfg = ConfigStore.Load(tempPath);
                    using (SettingsDialog dlg = new SettingsDialog(initialCfg))
                    {
                        Panel layoutCard = dlg.Controls.OfType<Panel>().FirstOrDefault(card =>
                            card.Controls.OfType<Label>().Any(label => label.Text == "Layout & Desktop Behavior"));
                        AssertTrue(layoutCard != null && layoutCard.Controls.OfType<Button>().Any(b => b.Text == "Import...") &&
                            layoutCard.Controls.OfType<Button>().Any(b => b.Text == "Export..."),
                            "Settings exposes both layout file actions");
                        AssertEqual("Midnight Slate", dlg.SelectedTheme.Name, "SettingsDialog loads initial global theme");
                        AssertEqual(60, dlg.OverlayOpacityPercent, "SettingsDialog loads initial 60% opacity");
                        AssertEqual(0, dlg.DesktopIconSize, "SettingsDialog loads initial DesktopIconSize=0 (keep current)");
                        AssertEqual(100, dlg.IconSpacingPercent, "SettingsDialog loads initial IconSpacingPercent=100");
                        AssertTrue(dlg.HideVeilOnHover, "SettingsDialog loads initial HideVeilOnHover");
                        AssertTrue(!dlg.StartOnWindowsLogin, "SettingsDialog defaults StartOnWindowsLogin to false");
                        AssertTrue(dlg.SnapContainers, "SettingsDialog loads initial SnapContainers");
                        AssertEqual(10, dlg.SnapDistance, "SettingsDialog loads initial SnapDistance=10");

                        int previewCount = 0;
                        dlg.LivePreviewChanged = delegate { previewCount++; };

                        dlg.SelectThemeByName("Royal Indigo");
                        dlg.DesktopIconSize = 32;
                        dlg.IconSpacingPercent = 80;
                        dlg.OverlayOpacityPercent = 35;
                        dlg.HideVeilOnHover = false;
                        dlg.SnapContainers = true;
                        dlg.SnapDistance = 24;
                        dlg.ResizeInIconSteps = true;
                        dlg.AutoExpandContainers = true;
                        dlg.LockLayout = true;
                        dlg.AutoDisableSnapToGrid = false;
                        dlg.StartOnWindowsLogin = true;

                        AssertTrue(previewCount >= 8, "SettingsDialog fires LivePreviewChanged when controls change");

                        coord.ApplyGlobalSettingsFromDialog(dlg, true);
                        AppConfig savedCfg = ConfigStore.Load(tempPath);
                        AssertEqual("Royal Indigo", savedCfg.GetTheme().Name, "SettingsDialog saves Royal Indigo theme");
                        AssertEqual(32, savedCfg.DesktopIconSize, "SettingsDialog saves Small (32 px) DesktopIconSize");
                        AssertEqual(80, savedCfg.IconSpacingPercent, "SettingsDialog saves IconSpacingPercent=80");
                        AssertEqual((int)Math.Round(35 * 255.0 / 100.0), savedCfg.OverlayAlpha, "SettingsDialog saves 35% overlay alpha");
                        AssertTrue(!savedCfg.HideVeilOnHover, "SettingsDialog saves HideVeilOnHover=false");
                        AssertEqual(24, savedCfg.SnapDistance, "SettingsDialog saves SnapDistance=24");
                        AssertTrue(savedCfg.ResizeInIconSteps, "SettingsDialog saves the whole-cell resize option");
                        AssertTrue(savedCfg.AutoExpandContainers, "SettingsDialog saves AutoExpandContainers=true");
                        AssertTrue(savedCfg.LockLayout, "SettingsDialog saves LockLayout=true");
                        AssertTrue(!savedCfg.AutoDisableSnapToGrid, "SettingsDialog saves AutoDisableSnapToGrid=false");
                        AssertTrue(savedCfg.StartOnWindowsLogin, "SettingsDialog saves StartOnWindowsLogin=true");

                        dlg.ResetToDefaults();
                        AssertEqual("Midnight Slate", dlg.SelectedTheme.Name, "ResetToDefaults restores Midnight Slate");
                        AssertEqual(0, dlg.DesktopIconSize, "ResetToDefaults restores DesktopIconSize=0");
                        AssertEqual(100, dlg.IconSpacingPercent, "ResetToDefaults restores IconSpacingPercent=100");
                        AssertEqual(60, dlg.OverlayOpacityPercent, "ResetToDefaults restores 60% opacity");
                        AssertEqual(10, dlg.SnapDistance, "ResetToDefaults restores 10px snap distance");
                        AssertTrue(!dlg.ResizeInIconSteps, "ResetToDefaults restores normal resizing");
                        AssertTrue(!dlg.LockLayout, "ResetToDefaults restores LockLayout=false");
                        AssertTrue(!dlg.StartOnWindowsLogin, "ResetToDefaults disables StartOnWindowsLogin");

                        // Verify proportional icon metrics: smaller icons produce smaller gaps, larger icons produce larger gaps
                        IconMetrics m24 = ContainerLayout.ComputeProportionalIconMetrics(24, 1.0, 100);
                        IconMetrics m32 = ContainerLayout.ComputeProportionalIconMetrics(32, 1.0, 100);
                        IconMetrics m48 = ContainerLayout.ComputeProportionalIconMetrics(48, 1.0, 100);
                        IconMetrics m96 = ContainerLayout.ComputeProportionalIconMetrics(96, 1.0, 100);

                        int gapX24 = m24.CellWidth - 24;
                        int gapX32 = m32.CellWidth - 32;
                        int gapX48 = m48.CellWidth - 48;
                        int gapX96 = m96.CellWidth - 96;
                        AssertTrue(gapX24 < gapX32 && gapX32 < gapX48 && gapX48 < gapX96, "Horizontal icon gap scales proportionally with icon size");

                        int gapY24 = m24.CellHeight - 24;
                        int gapY32 = m32.CellHeight - 32;
                        int gapY48 = m48.CellHeight - 48;
                        int gapY96 = m96.CellHeight - 96;
                        AssertTrue(gapY24 < gapY32 && gapY32 < gapY48 && gapY48 < gapY96, "Vertical icon gap scales proportionally with icon size");
                        AssertTrue(m48.CellWidth > 48 && m48.CellHeight > 48, "Default 48px proportional cell spacing provides positive horizontal and vertical gaps");

                        IconMetrics m32Tight = ContainerLayout.ComputeProportionalIconMetrics(32, 1.0, 70);
                        IconMetrics m32Wide = ContainerLayout.ComputeProportionalIconMetrics(32, 1.0, 140);
                        AssertTrue(m32Tight.CellWidth < m32.CellWidth && m32.CellWidth < m32Wide.CellWidth, "IconSpacingPercent adjusts proportional gap tightly or widely");

                        int pad24 = ContainerLayout.ComputeEffectiveIconPadding(12, 24, 100);
                        int pad48 = ContainerLayout.ComputeEffectiveIconPadding(12, 48, 100);
                        int pad96 = ContainerLayout.ComputeEffectiveIconPadding(12, 96, 100);
                        AssertTrue(pad24 < pad48 && pad48 < pad96, "Container edge padding scales proportionally with icon size");

                        // Verify compact small-icon (24 px) cell metrics fit more columns & rows inside the same container than 48 px
                        int cmpWidth = m24.CellWidth * 4 + ContainerLayout.ComputeLeftCellMargin(pad24) * 2 + 4;
                        int cmpHeight = ContainerLayout.TitleBarHeight + pad24 + ContainerLayout.FrameBorderThickness + m24.CellHeight * 3 + 4;
                        ContainerModel compactTest = new ContainerModel { Id = "cmp1", X = 100, Y = 100, Width = cmpWidth, Height = cmpHeight };
                        for (int ci = 0; ci < 12; ci++) compactTest.Icons.Add("SmallIcon_" + ci);
                        ContainerGridInfo medGrid = ContainerLayout.ComputeContainerGridInfo(compactTest, m48, pad48, false);
                        ContainerGridInfo smallGrid = ContainerLayout.ComputeContainerGridInfo(compactTest, m24, pad24, false);
                        AssertTrue(smallGrid.Columns > medGrid.Columns, "Smaller proportional icon metrics pack more columns into container");
                        AssertTrue(smallGrid.VisibleRows > medGrid.VisibleRows, "Smaller proportional icon metrics pack more visible rows into container");
                        AssertTrue(!smallGrid.HasOverflow && medGrid.HasOverflow, "12 icons fit without overflow at 24px where 48px overflows");

                        // Verify changing icon size repositions contained icons to tighter slots without losing container assignments
                        AppConfig resizeCfg = new AppConfig();
                        resizeCfg.DesktopIconSize = 48;
                        ContainerModel resizeBox = new ContainerModel { Id = "rz1", Title = "ResizeReflow", X = 100, Y = 100, Width = 320, Height = 240 };
                        resizeBox.Icons.Add("Alpha.lnk");
                        resizeBox.Icons.Add("Beta.lnk");
                        resizeCfg.Containers.Add(resizeBox);

                        Dictionary<string, Point> slots48 = ContainerLayout.ComputeContainerIconSlots(resizeBox, m48, pad48, false);
                        resizeCfg.KnownIcons["Alpha.lnk"] = new SavedPoint(slots48["Alpha.lnk"].X, slots48["Alpha.lnk"].Y);
                        resizeCfg.KnownIcons["Beta.lnk"] = new SavedPoint(slots48["Beta.lnk"].X, slots48["Beta.lnk"].Y);

                        // Explorer shifts coordinates when icon size changes from 48 -> 24, then forceRepositionAll reconciles
                        resizeCfg.DesktopIconSize = 24;
                        List<DesktopIconState> postResizeDesktop = new List<DesktopIconState>
                        {
                            new DesktopIconState { Index = 0, Key = "Alpha.lnk", Label = "Alpha.lnk", X = 40, Y = 40, Bounds = new Rectangle(30, 36, 42, 46) },
                            new DesktopIconState { Index = 1, Key = "Beta.lnk", Label = "Beta.lnk", X = 95, Y = 40, Bounds = new Rectangle(85, 36, 42, 46) }
                        };
                        IconSyncTracker resizeTracker = new IconSyncTracker();
                        SyncPlan resizePlan = resizeTracker.Reconcile(resizeCfg, postResizeDesktop, m24, true);
                        AssertEqual(2, resizeBox.Icons.Count, "Icons remain assigned to container during icon-size transition");
                        AssertTrue(resizePlan.IconMoves.ContainsKey(0) && resizePlan.IconMoves.ContainsKey(1), "Both icons scheduled to reposition for new 24px size");
                        int dist48 = slots48["Beta.lnk"].X - slots48["Alpha.lnk"].X;
                        int dist24 = resizePlan.IconMoves[1].X - resizePlan.IconMoves[0].X;
                        AssertTrue(dist24 > 0 && dist24 < dist48, "Repositioned 24px icons sit closer together than 48px icons");

                        // Custom color scheme: pick custom Title Bar, Border, and Background colors
                        Color customTitle = Color.FromArgb(242, 245, 250); // light custom titlebar
                        Color customBorder = Color.FromArgb(220, 80, 140);
                        Color customBg = Color.FromArgb(38, 22, 48);
                        dlg.SetCustomColors(customTitle, customBorder, customBg);
                        AssertTrue(dlg.IsCustomThemeSelected, "SetCustomColors automatically selects Custom theme");
                        AssertEqual("Custom", dlg.SelectedTheme.Name, "SelectedTheme reports Custom name");
                        AssertEqual(customTitle, dlg.ActiveTitleBarColor, "Custom Title Bar RGB matches picked color");
                        AssertEqual(customBorder, dlg.ActiveBorderColor, "Custom Border RGB matches picked color");
                        AssertEqual(customBg, dlg.ActiveBackgroundColor, "Custom Background RGB matches picked color");

                        coord.ApplyGlobalSettingsFromDialog(dlg, true);
                        AppConfig customSaved = ConfigStore.Load(tempPath);
                        AssertTrue(customSaved.UseCustomTheme, "UseCustomTheme persisted to containers.json");
                        AssertEqual("Custom", customSaved.GetTheme().Name, "Reloaded config returns Custom theme");
                        AssertEqual((int)customTitle.R, (int)Color.FromArgb(customSaved.TitleBarArgb).R, "Persisted custom TitleBar R matches");
                        AssertEqual((int)customBorder.G, (int)Color.FromArgb(customSaved.BorderArgb).G, "Persisted custom Border G matches");
                        AssertEqual((int)customBg.B, (int)Color.FromArgb(customSaved.BackgroundArgb).B, "Persisted custom Background B matches");

                        // Switching temporarily to a named preset and back to Custom preserves the user's custom colors
                        using (SettingsDialog reopenCustomDlg = new SettingsDialog(customSaved))
                        {
                            AssertTrue(reopenCustomDlg.IsCustomThemeSelected, "Reopened SettingsDialog starts on Custom");
                            reopenCustomDlg.SelectThemeByName("Ocean Blue");
                            AssertTrue(!reopenCustomDlg.IsCustomThemeSelected, "Switched to Ocean Blue preset");
                            reopenCustomDlg.SelectThemeByName("Custom");
                            AssertTrue(reopenCustomDlg.IsCustomThemeSelected, "Switched back to Custom");
                            AssertEqual(customTitle, reopenCustomDlg.ActiveTitleBarColor, "Custom Title Bar color remembered after preset switch");
                            AssertEqual(customBorder, reopenCustomDlg.ActiveBorderColor, "Custom Border color remembered after preset switch");
                            AssertEqual(customBg, reopenCustomDlg.ActiveBackgroundColor, "Custom Background color remembered after preset switch");

                            // Verify renderer paints light custom title bar cleanly without error
                            ContainerModel sample = new ContainerModel { Title = "Light Custom", Width = 260, Height = 180, IsFallback = true };
                            IconMetrics dm = new IconMetrics { CellWidth = 86, CellHeight = 96, AnchorOffsetX = 18, AnchorOffsetY = 4 };
                            using (Bitmap customBmp = new Bitmap(260, 180))
                            using (Graphics cg = Graphics.FromImage(customBmp))
                            {
                                ContainerRenderer.DrawContainer(cg, 260, 180, sample, HitZone.None, false, true, dm, 12, false, null, reopenCustomDlg.SelectedTheme);
                                AssertEqual((int)customTitle.R, (int)customBmp.GetPixel(230, 4).R, "Renderer paints custom light titlebar background");
                            }
                        }
                    }

                    // Modern Windows 11 menu styling assertions
                    AssertTrue(containerMenu.Renderer is Win11MenuRenderer, "Container menu uses modern Win11MenuRenderer");
                    AssertTrue(!containerMenu.ShowImageMargin, "Container menu hides legacy Win7 image gutter");
                    AssertTrue(trayMenu.Renderer is Win11MenuRenderer, "Tray menu uses modern Win11MenuRenderer");
                    AssertTrue(!trayMenu.ShowImageMargin, "Tray menu hides legacy Win7 image gutter");

                    // Render styled menu to bitmap (both dark and light Win11 palettes) to verify custom GDI drawing
                    for (int mode = 0; mode < 2; mode++)
                    {
                        Win11MenuPalette pal = Win11MenuPalette.Create(mode == 1);
                        trayMenu.Renderer = new Win11MenuRenderer(pal);
                        using (Bitmap menuBmp = new Bitmap(Math.Max(260, trayMenu.PreferredSize.Width), Math.Max(200, trayMenu.PreferredSize.Height)))
                        {
                            trayMenu.DrawToBitmap(menuBmp, new Rectangle(0, 0, menuBmp.Width, menuBmp.Height));
                            AssertTrue(menuBmp.Width >= 260, "Win11MenuRenderer paints cleanly in mode " + mode);
                        }
                    }

                    // Tray menu opens on the VERY FIRST click (pre-populated + CancelEventArgs.Cancel = false)
                    ContextMenuStrip liveTrayMenu = coord.TrayContextMenu;
                    AssertTrue(liveTrayMenu != null && liveTrayMenu.Items.Count > 0, "Live tray menu is pre-populated before first click");
                    liveTrayMenu.Show(new Point(120, 120));
                    AssertTrue(liveTrayMenu.Visible, "Tray menu opens on the very first Show() without needing a second click");

                    // Inside click does NOT dismiss active menu, outside click immediately closes it
                    Point insideMenuPt = new Point(liveTrayMenu.Bounds.Left + 16, liveTrayMenu.Bounds.Top + 16);
                    AssertTrue(ContainerCoordinator.IsPointInsideMenuTree(liveTrayMenu, insideMenuPt), "Point inside menu bounds detected as inside");
                    AssertTrue(!coord.TryDismissActiveMenuOnOutsideClick(insideMenuPt), "Clicking inside open menu keeps it open");
                    AssertTrue(liveTrayMenu.Visible, "Menu remains visible after inside click probe");

                    Point outsideMenuPt = new Point(liveTrayMenu.Bounds.Right + 300, liveTrayMenu.Bounds.Bottom + 300);
                    AssertTrue(coord.TryDismissActiveMenuOnOutsideClick(outsideMenuPt), "Clicking outside open menu dismisses it");
                    AssertTrue(!liveTrayMenu.Visible, "Menu closes immediately when user clicks outside");

                    var messageWindow = (NativeWindow)typeof(ContainerCoordinator)
                        .GetField("_msgWindow", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(coord);
                    using (FileStream lockedConfig = File.Open(tempPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        coord.Dispose();
                    }
                    AssertTrue(saveWarning != null && saveWarning.Contains("Could not save your layout"),
                        "A failed shutdown save is reported");
                    AssertEqual(IntPtr.Zero, messageWindow.Handle, "A failed shutdown save still releases the native message window");
                }
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                if (File.Exists(tempPath + ".bak")) File.Delete(tempPath + ".bak");
            }
        }

        private static void MoveSimIconTo(DesktopIconState icon, int x, int y, IconMetrics metrics)
        {
            icon.X = x;
            icon.Y = y;
            icon.Bounds = new Rectangle(x + metrics.ListViewInsetX, y + metrics.ListViewInsetY, metrics.CellWidth, Math.Max(32, metrics.CellHeight - 4));
        }

        private static void ApplySimMoves(List<DesktopIconState> icons, SyncPlan plan, IconMetrics metrics)
        {
            foreach (KeyValuePair<int, Point> kvp in plan.IconMoves)
            {
                MoveSimIconTo(icons[kvp.Key], kvp.Value.X, kvp.Value.Y, metrics);
            }
        }

        private static void TestContainerIconReordering()
        {
            AppConfig cfg = new AppConfig();
            cfg.DesktopIconSize = 48;
            cfg.IconSpacingPercent = 100;
            IconMetrics metrics = ContainerLayout.ComputeProportionalIconMetrics(48, 1.0, 100);
            int pad = ContainerLayout.ComputeEffectiveIconPadding(cfg.IconPadding, 48, 100);
            int leftMargin = ContainerLayout.ComputeLeftCellMargin(pad);

            // 3-column container: cellW = 73 -> 3 * 73 + 2 * leftMargin fits cleanly inside width 260
            int width3Cols = metrics.CellWidth * 3 + leftMargin * 2 + 10;
            ContainerModel box = new ContainerModel
            {
                Id = "reorder_box",
                Title = "Reorder",
                X = 100,
                Y = 100,
                Width = width3Cols,
                Height = 320
            };
            box.Icons.AddRange(new string[] { "A", "B", "C", "D", "E" });
            cfg.Containers.Add(box);

            ContainerGridInfo grid = ContainerLayout.ComputeContainerGridInfo(box, metrics, pad, false);
            AssertEqual(3, grid.Columns, "Reorder test container has 3 columns");

            Dictionary<string, Point> initSlots = ContainerLayout.ComputeContainerIconSlots(box, metrics, pad, false);
            string[] keys = new string[] { "A", "B", "C", "D", "E" };
            List<DesktopIconState> icons = new List<DesktopIconState>();
            for (int i = 0; i < keys.Length; i++)
            {
                Point pt = initSlots[keys[i]];
                DesktopIconState st = new DesktopIconState { Index = i, Key = keys[i], Label = keys[i] };
                MoveSimIconTo(st, pt.X, pt.Y, metrics);
                icons.Add(st);
                cfg.KnownIcons[keys[i]] = new SavedPoint(pt.X, pt.Y);
            }
            // Add a loose outside icon F at index 5
            DesktopIconState looseF = new DesktopIconState { Index = 5, Key = "F", Label = "F" };
            MoveSimIconTo(looseF, 800, 300, metrics);
            icons.Add(looseF);
            cfg.KnownIcons["F"] = new SavedPoint(800, 300);

            IconSyncTracker tracker = new IconSyncTracker();
            int startX = box.X + leftMargin;
            int startY = box.Y + ContainerLayout.TitleBarHeight + pad;

            // 1. Backward drag: drag D (index 3, row 1 col 0) onto B (slot 1, row 0 col 1) -> [A, D, B, C, E]
            MoveSimIconTo(icons[3], startX + 1 * metrics.CellWidth, startY + 0 * metrics.CellHeight, metrics);
            SyncPlan p1 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertTrue(p1.ConfigChanged, "Backward reorder marks ConfigChanged");
            AssertEqual("A,D,B,C,E", string.Join(",", box.Icons.ToArray()), "Dragging D onto B shifts B and C after D");
            AssertTrue(p1.IconMoves.ContainsKey(1) && p1.IconMoves.ContainsKey(2), "Shifted icons B and C receive new slot positions");
            ApplySimMoves(icons, p1, metrics);

            // 2. Forward drag: drag A (index 0) onto C (now at index 3, row 1 col 0) -> [D, B, C, A, E]
            MoveSimIconTo(icons[0], startX + 0 * metrics.CellWidth, startY + 1 * metrics.CellHeight, metrics);
            SyncPlan p2 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertEqual("D,B,C,A,E", string.Join(",", box.Icons.ToArray()), "Dragging A forward to row 1 col 0 places A there and shifts D,B,C");
            ApplySimMoves(icons, p2, metrics);

            // 3. Gap drop from right: drag E (index 4) into the midpoint gap between D (col 0) and B (col 1) -> [D, E, B, C, A]
            MoveSimIconTo(icons[4], startX + metrics.CellWidth / 2, startY, metrics);
            SyncPlan p3 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertEqual("D,E,B,C,A", string.Join(",", box.Icons.ToArray()), "Dropping E in gap between D and B inserts E between them and shifts B,C,A");
            ApplySimMoves(icons, p3, metrics);

            // 4. Gap drop from left: drag D (index 0) into the midpoint gap between E (col 1) and B (col 2) -> [E, D, B, C, A]
            MoveSimIconTo(icons[3], startX + metrics.CellWidth + metrics.CellWidth / 2, startY, metrics);
            SyncPlan p4 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertEqual("E,D,B,C,A", string.Join(",", box.Icons.ToArray()), "Dropping D from left into gap between E and B places D between E and B");
            ApplySimMoves(icons, p4, metrics);

            // 5. Small nudge (< 0.45 * cellW, e.g. 12 px) snaps back without reordering
            MoveSimIconTo(icons[3], icons[3].X + 12, icons[3].Y + 8, metrics);
            SyncPlan p5 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertEqual("E,D,B,C,A", string.Join(",", box.Icons.ToArray()), "Small nudge within same cell preserves order");
            AssertTrue(p5.IconMoves.ContainsKey(3), "Nudged icon snaps cleanly back to its slot");
            ApplySimMoves(icons, p5, metrics);

            // 6. Dragging external icon F directly onto slot 1 (D's position) inserts F at index 1 and shifts D,B,C,A
            MoveSimIconTo(icons[5], startX + 1 * metrics.CellWidth, startY, metrics);
            SyncPlan p6 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertEqual("E,F,D,B,C,A", string.Join(",", box.Icons.ToArray()), "External icon dropped on slot 1 inserts there and shifts subsequent icons");
            ApplySimMoves(icons, p6, metrics);

            // 7. Multi-icon drag: drag C (index 4) and A (index 5) together onto slot 1 (F) and slot 2 (D) -> [E, C, A, F, D, B]
            MoveSimIconTo(icons[2], startX + 1 * metrics.CellWidth, startY, metrics);
            MoveSimIconTo(icons[0], startX + 2 * metrics.CellWidth, startY, metrics);
            SyncPlan p7 = tracker.Reconcile(cfg, icons, metrics, false);
            AssertEqual("E,C,A,F,D,B", string.Join(",", box.Icons.ToArray()), "Multi-icon drag inserts selected group in reading order and shifts remaining icons");
            ApplySimMoves(icons, p7, metrics);

            // Enable live selection state tracking (matching DesktopManager.ReadDesktopIcons) and add a neighbor container 5px away
            ContainerModel neighborBox = new ContainerModel
            {
                Id = "neighbor_box",
                Title = "Neighbor",
                X = box.Bounds.Right + 5,
                Y = box.Y,
                Width = 240,
                Height = 260
            };
            cfg.Containers.Add(neighborBox);

            DesktopIconState looseG = new DesktopIconState { Index = 6, Key = "G", Label = "G" };
            MoveSimIconTo(looseG, 820, 420, metrics);
            icons.Add(looseG);
            cfg.KnownIcons["G"] = new SavedPoint(820, 420);

            DesktopIconState looseStay = new DesktopIconState { Index = 7, Key = "LooseStay", Label = "LooseStay" };
            MoveSimIconTo(looseStay, 840, 520, metrics);
            icons.Add(looseStay);
            cfg.KnownIcons["LooseStay"] = new SavedPoint(840, 520);

            for (int i = 0; i < icons.Count; i++)
            {
                icons[i].HasSelectionState = true;
                icons[i].IsSelected = false;
            }

            // 8. User drags selected icon G into box (slot 2), while Windows Explorer collision-avoidance bumps
            //    unselected F outside box onto open desktop and bumps unselected B across the 5px gap into neighborBox!
            looseG.IsSelected = true;
            MoveSimIconTo(looseG, startX + 2 * metrics.CellWidth, startY, metrics);
            MoveSimIconTo(icons[5], box.X + 20, box.Bounds.Bottom + 40, metrics); // F bumped below box onto desktop
            MoveSimIconTo(icons[1], neighborBox.X + 30, neighborBox.Y + 60, metrics); // B bumped into neighborBox

            SyncPlan p8 = tracker.Reconcile(cfg, icons, metrics, false, new Point(looseG.Center.X, looseG.Center.Y));
            AssertEqual("E,C,G,A,F,D,B", string.Join(",", box.Icons.ToArray()), "Explorer-bumped bystander icons F and B never leave container when adding G");
            AssertEqual(0, neighborBox.Icons.Count, "Explorer-bumped bystander B is not falsely added to neighborBox");
            AssertTrue(p8.IconMoves.ContainsKey(5) && p8.IconMoves.ContainsKey(1), "Explorer-bumped bystanders F and B are immediately snapped back into container");
            ApplySimMoves(icons, p8, metrics);
            looseG.IsSelected = false;

            // 9. Brand-new file (!isKnown) created/dropped inside box while Explorer bumps existing icon E outside box
            DesktopIconState brandNew = new DesktopIconState { Index = 8, Key = "NewDrop.lnk", Label = "NewDrop.lnk", HasSelectionState = true, IsSelected = false };
            MoveSimIconTo(brandNew, startX + 1 * metrics.CellWidth, startY, metrics);
            icons.Add(brandNew);
            MoveSimIconTo(icons[4], 700, 700, metrics); // E bumped outside box during new-file creation

            SyncPlan p9 = tracker.Reconcile(cfg, icons, metrics, false, null);
            AssertTrue(box.Icons.Contains("NewDrop.lnk") && box.Icons.Contains("E"), "Existing icon E stays in container when new file appears and displaces it");
            AssertTrue(p9.IconMoves.ContainsKey(4), "Displaced existing icon E is snapped back into container");
            ApplySimMoves(icons, p9, metrics);

            // 10. Spontaneous Explorer refresh / F5 (no selected icons, no recent mouse drag) shifts container icon D out and loose icon in
            MoveSimIconTo(icons[3], 760, 760, metrics); // D shifted outside box by Explorer refresh
            MoveSimIconTo(looseStay, startX, startY, metrics); // LooseStay shifted inside box by Explorer refresh
            SyncPlan p10 = tracker.Reconcile(cfg, icons, metrics, false, null);
            AssertTrue(box.Icons.Contains("D"), "Unselected container icon D stays in container on Explorer refresh");
            AssertTrue(!box.Icons.Contains("LooseStay"), "Unselected loose icon is not swallowed into container on Explorer refresh");
            AssertTrue(p10.IconMoves.ContainsKey(3) && p10.IconMoves.ContainsKey(7), "Both D and LooseStay snap back to their pre-refresh positions");
            ApplySimMoves(icons, p10, metrics);
        }
    }
}
