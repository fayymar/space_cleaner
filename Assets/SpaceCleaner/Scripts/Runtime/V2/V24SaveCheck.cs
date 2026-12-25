using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.4 check of real earlier saves: <c>-sc-qa &lt;dir&gt; -sc-v2-import &lt;folder with COPIES&gt; -sc-v2-savecheck &lt;dir&gt;</c> (QA mode only).
    /// The copies are placed in the fresh QA profile before the game starts, so the usual start-up code continues them. Writes what
    /// was loaded, plays ten seconds, saves, and reads the new V2.4 file back.
    /// </summary>
    public sealed class V24SaveCheck : MonoBehaviour
    {
        private static string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-savecheck");
            if (_dir == null || !V2QaMode.TryEnter("V24SaveCheck"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            var go = new GameObject("V24SaveCheck");
            DontDestroyOnLoad(go);
            go.AddComponent<V24SaveCheck>();
        }

        private static string State(V2Root root)
        {
            var g = root.Game;
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("seed=" + g.World.Seed.ToString("X16"));
            sb.AppendLine("originals=" + g.Ledger.OriginalCount + " pieces=" + g.Ledger.PieceCount);
            sb.AppendLine("credits_cents=" + g.Wallet.CreditsCents.ToString(c));
            sb.AppendLine("play_seconds=" + g.PlaySeconds.ToString("0.0", c));
            sb.AppendLine("backpack=" + root.BackpackCount + " containers=" + root.Containers.Owned);
            foreach (var it in g.Catalog.Items)
            {
                int level = g.Shop.LevelOf(it.Id);
                if (level > 0)
                {
                    sb.Append(it.Id + ":" + level + " ");
                }
            }

            return sb.AppendLine().ToString();
        }

        private IEnumerator Start()
        {
            V2Root root = null;
            for (int i = 0; i < 1200 && root == null; i++)
            {
                root = V2Root.Active;
                yield return null;
            }

            if (root == null)
            {
                Application.Quit(2);
                yield break;
            }

            var log = new StringBuilder();
            log.AppendLine("continued_from_earlier=" + root.ContinuedFromEarlier + " refund_cents=" + root.Game.LegacyRefundCents);
            log.AppendLine("--- loaded").Append(State(root));
            yield return new WaitForSeconds(3f);
            yield return Frame("loaded");
            yield return new WaitForSeconds(7f);
            bool ok = root.Save();
            log.AppendLine("--- after ten seconds, saved=" + ok).Append(State(root));
            bool back = Core.V2.V2SaveStore.TryLoad(root.SaveDirectory, out var data, out string error);
            var again = back ? Core.V2.V2Game.TryRestore(data, out error) : null;
            log.AppendLine("--- read back=" + (again != null) + (again == null ? " error=" + error : " credits_cents=" + again.Wallet.CreditsCents + " pieces=" + again.Ledger.PieceCount));
            File.WriteAllText(Path.Combine(_dir, "savecheck.txt"), log.ToString());
            Application.Quit(again != null ? 0 : 3);
        }

        private static IEnumerator Frame(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
