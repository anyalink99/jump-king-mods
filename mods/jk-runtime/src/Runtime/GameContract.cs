using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using JumpKing.Player;

namespace JKRuntime
{
    // read-only contract backed by compiled NativeGameMembers accessors
    /// <summary>reviewed private native-field access. Available means signatures exist, KnownFingerprint separately identifies audited executable behavior</summary>
    public sealed class GameContract
    {
        public string Fingerprint { get; private set; }
        public bool KnownFingerprint { get; private set; }
        public bool Available { get; private set; }
        public string[] Findings { get { return (string[])findings.Clone(); } }
        private readonly string[] findings;

        internal GameContract()
        {
            var report = new List<string>();
            bool available = true;
            NativeGameMembers.ValidateCore(report, ref available);
            Available = available;
            try
            {
                using (var stream = File.OpenRead(typeof(PlayerEntity).Assembly.Location))
                using (var sha = SHA256.Create())
                    Fingerprint = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception error) { Fingerprint = "unavailable"; report.Add("fingerprint: " + error.Message); }
            KnownFingerprint = Fingerprint == "476f2033b8b614ec97b04311799b2b78239397a2fe8018c77bb45a1f946ffc88";
            report.Add(KnownFingerprint ? "Known installed game fingerprint." : "Unrecognized game fingerprint; structural checks are not a gameplay verification.");
            report.Add(Available ? "Read-only jump/body contract validated." : "Contract capability unavailable; no private writes attempted.");
            findings = report.ToArray();
        }

        /// <summary>read the current native jump-node slot, including an installed subclass. never cache it across controller changes</summary>
        public JumpState GetJumpState(PlayerEntity player)
        {
            Check();
            if (player == null) throw new ArgumentNullException("player");
            return NativeGameMembers.GetJumpState(player);
        }

        /// <summary>read the native physics charge timer, not wall-clock input duration</summary>
        public float ReadChargeTimer(JumpState state)
        {
            Check();
            if (state == null) throw new ArgumentNullException("state");
            return NativeGameMembers.GetJumpTimer(state);
        }

        public string[] DescribeBody(BodyComp body)
        {
            Check();
            if (body == null) throw new ArgumentNullException("body");
            var result = new List<string>();
            foreach (var behaviour in body.GetBehaviourList()) result.Add(behaviour.GetType().FullName);
            return result.ToArray();
        }

        private void Check()
        { RuntimeApi.Kernel.CheckThread(); if (!Available) throw new InvalidOperationException(string.Join("; ", findings)); }
    }
}
