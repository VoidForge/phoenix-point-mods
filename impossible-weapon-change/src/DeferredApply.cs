using System.Collections;
using UnityEngine;

namespace ImpossibleWeaponChange
{
    /// <summary>
    /// The other mods' level-start hooks run in mod-ID order inside one
    /// synchronous loop. A coroutine that waits one frame therefore runs after
    /// every one of them, including TFTV's nerf, whatever order the IDs sort
    /// in. This keeps the mod from depending on its own ID or on TFTV's order.
    /// </summary>
    public sealed class DeferredApply : MonoBehaviour
    {
        private ImpossibleWeaponChangeMod _mod;
        private bool _scheduled;

        internal void Schedule(ImpossibleWeaponChangeMod mod)
        {
            _mod = mod;
            if (_scheduled)
            {
                return;
            }

            _scheduled = true;
            StartCoroutine(RunNextFrame());
        }

        private IEnumerator RunNextFrame()
        {
            yield return null;
            _scheduled = false;

            ImpossibleWeaponChangeMod mod = _mod;
            _mod = null;
            if (mod != null)
            {
                mod.ApplyDeferredNow();
            }
        }
    }
}
