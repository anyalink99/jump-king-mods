using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MegaMappingExpansion.Api;

namespace MegaMappingExpansion.Construction
{
    internal static partial class PrimitiveRegistry
    {
        private static void ExtraFields(ComponentRegistry r){InteractiveFields(r);PolicyFields(r);MotionFields(r);RecoveryFields(r);RecordingFields(r);}
    }
    internal sealed partial class SceneProgram
    {
        private void PrepareExtras(){PrepareInteractive();PreparePolicies();PrepareTracks();PrepareRecovery();PrepareRecordings();}
        private void ValidateExtras(){ValidateInteractive();ValidatePolicies();ValidateTracks();ValidateRecovery();ValidateRecordings();}
        private void StepExtras(double dt,double pd){StepPolicies(pd);StepTracks(dt,pd);if(dt>0){StepRecovery();SampleRecordings();}}
        private bool ExtraAction(ActionData a,SceneEventSample cause){return InteractiveAction(a,cause)||RecordingAction(a,cause)||RecoveryAction(a,cause)||TrackAction(a,cause)||PolicyAction(a,cause);}
    }
    internal sealed partial class PlacementCompiler
    {
        private bool Special(XElement e){return InteractiveElement(e)||RecordingElement(e)||RecoveryElement(e)||SceneElement(e)||PolicyElement(e);}
    }
}
