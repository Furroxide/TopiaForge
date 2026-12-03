using System;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiSurface
        {
            private TopiaForgeSurfaceMotion? hudMotion;
            private TopiaForgeWidget? retiringHud;
            private Action? finishHudExit;
            private bool hudPainted;
            private bool hudLeaving;

            internal void AttachHudMotion(TopiaForgeSurfaceMotion motion)
            {
                hudMotion = motion;
                finishHudExit = FinishHudExit;
                widget!.SetShown(false);
            }

            private void StartHudEntrance()
            {
                if (hudMotion == null) return;
                hudPainted = true;
                hudLeaving = false;
                placement?.HoldMotionPosition(dockHandle, false);
                hudMotion.Play(entering: true);
                ObserveHudMotionStart();
            }

            private void StartHudExit()
            {
                if (hudLeaving) return;
                hudLeaving = true;
                placement?.HoldMotionPosition(dockHandle, true);
                hudMotion!.Play(entering: false, finishHudExit);
                if (hudLeaving) ObserveHudMotionStart();
            }

            partial void ObserveHudMotionStart();

            private void CancelHudMotion()
            {
                hudMotion?.Cancel();
                hudPainted = hudLeaving = false;
                placement?.HoldMotionPosition(dockHandle, false);
            }

            private void FinishHudExit()
            {
                hudPainted = hudLeaving = false;
                var retired = retiringHud;
                retiringHud = null;
                if (retired == null)
                {
                    if (!hudMotion!.Destroyed && widget?.Go != null) widget.SetShown(false);
                    placement?.SetShown(dockHandle, false);
                    placement?.HoldMotionPosition(dockHandle, false);
                    return;
                }

                placement?.Remove(dockHandle);
                placement = null;
                try
                {
                    if (!hudMotion!.Destroyed && retired.Go != null) retired.Destroy();
                }
                finally { ReleaseViewResources(); }
            }
        }
    }
}
