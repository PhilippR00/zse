using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Shared allocation-free MaterialPropertyBlock hit-flash helper for ZombieEnemyController and RaiderEnemyController.
    /// Zero material instancing — preserves GPU Instancing & 8 GB VRAM budget.
    /// </summary>
    public static class EnemyHitFlashHelper
    {
        public static void ApplyFlash(Renderer[] renderers, ref MaterialPropertyBlock propBlock, Color flashColor)
        {
            if (renderers == null || renderers.Length == 0)
            {
                return;
            }

            if (propBlock == null)
            {
                propBlock = new MaterialPropertyBlock();
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                {
                    continue;
                }

                r.GetPropertyBlock(propBlock);
                propBlock.SetColor("_BaseColor", flashColor);
                r.SetPropertyBlock(propBlock);
            }
        }

        public static void ClearFlash(Renderer[] renderers)
        {
            if (renderers == null)
            {
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].SetPropertyBlock(null);
                }
            }
        }
    }
}
