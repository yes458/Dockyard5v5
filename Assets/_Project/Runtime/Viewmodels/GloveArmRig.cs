using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace FpsTraining
{
    /// <summary>
    /// The gloved arms on the official Animation Rigging package (1.2.1,
    /// pinned in the manifest): Animator + RigBuilder on this root, one Rig,
    /// two TwoBoneIKConstraints with elbow hints, built once by the editor
    /// builder. There is no hand-rolled solver and no Humanoid OnAnimatorIK.
    ///
    /// Timing, stated plainly: WeaponViewmodels writes the target Transforms
    /// in Update; this component runs later in Update (execution order),
    /// adds the wrist offsets, parks a hand whose weight is zero, writes the
    /// constraint weights and the finger pose - all before the Animator and
    /// its RigBuilder graph evaluate. LateUpdate would be too late and is
    /// not used. Whether that lands the same frame in 2022.3.62f3 is a Unity
    /// measurement still owed. Switching weapons never rebuilds the graph.
    ///
    /// One shared arm rig follows the active Grip socket, so shoulder
    /// geometry and bone reach are the modelled ones for every weapon.
    /// Animator culling is Always Animate: bounds culling must not stop IK.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class GloveArmRig : MonoBehaviour
    {
        public static readonly string[] FingerNames =
            { "Thumb", "Index", "Middle", "Ring", "Little" };
        public const float UpperArmLength = 0.32f;
        public const float ForearmLength = 0.30f;

        [SerializeField] private ViewmodelConfig _config;
        [SerializeField] private WeaponViewmodels _viewmodels;
        [SerializeField] private Transform _rightTarget;
        [SerializeField] private Transform _leftTarget;
        [SerializeField] private Transform _rightHint;
        [SerializeField] private Transform _leftHint;
        [SerializeField] private TwoBoneIKConstraint _rightIk;
        [SerializeField] private TwoBoneIKConstraint _leftIk;
        [SerializeField] private Transform[] _rightFingers = new Transform[15];
        [SerializeField] private Transform[] _leftFingers = new Transform[15];
        [SerializeField] private Transform _rightHand;
        [SerializeField] private Transform _leftHand;

        private Quaternion[] _rightRest, _leftRest;
        private Quaternion _rightHandRest, _leftHandRest;
        private Quaternion _rightHandRestInWeapon, _leftHandRestInWeapon;
        private bool _built;

        public static string[] FingerBoneNames(string side)
        {
            string[] names = new string[15];
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                    names[f * 3 + j] = FingerNames[f] + "_" + (j + 1) + "_" + side;
            return names;
        }

        public static string[] AllBoneNames()
        {
            List<string> names = new List<string> { "Root" };
            foreach (string side in new[] { "L", "R" })
            {
                names.Add("Arm_" + side);
                names.Add("Forearm_" + side);
                names.Add("Hand_" + side);
                names.AddRange(FingerBoneNames(side));
            }
            return names.ToArray();
        }

        /// <summary>Editor-time assembly, once. Targets live outside this
        /// root (they are written in world space); hints live inside it, so
        /// the elbow plane follows the gun.</summary>
        public void Configure(ViewmodelConfig config, WeaponViewmodels viewmodels,
            Transform rightTarget, Transform leftTarget)
        {
            _config = config;
            _viewmodels = viewmodels;
            _rightTarget = rightTarget;
            _leftTarget = leftTarget;

            Animator animator = GetComponent<Animator>();
            if (animator == null)
                animator = gameObject.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;

            _rightHint = Child("RightElbowHint", config.RightElbowHint);
            _leftHint = Child("LeftElbowHint", config.LeftElbowHint);
            Transform rigObject = Child("Rig", Vector3.zero);
            Rig rig = rigObject.gameObject.GetComponent<Rig>()
                ?? rigObject.gameObject.AddComponent<Rig>();
            rig.weight = 1f;
            _rightIk = Constraint(rigObject, "RightArmIK", "R",
                _rightTarget, _rightHint);
            _leftIk = Constraint(rigObject, "LeftArmIK", "L",
                _leftTarget, _leftHint);

            RigBuilder builder = GetComponent<RigBuilder>()
                ?? gameObject.AddComponent<RigBuilder>();
            builder.layers = new List<RigLayer> { new RigLayer(rig, true) };

            _rightHand = Bone("Hand_R");
            _leftHand = Bone("Hand_L");
            string[] right = FingerBoneNames("R"), left = FingerBoneNames("L");
            for (int i = 0; i < 15; i++)
            {
                _rightFingers[i] = Bone(right[i]);
                _leftFingers[i] = Bone(left[i]);
            }
            // A skinned viewmodel must not be culled by a rest-pose bounds.
            SkinnedMeshRenderer[] skinned =
                GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                skinned[i].updateWhenOffscreen = true;
                skinned[i].localBounds = new Bounds(new Vector3(0f, 0f, 0.2f),
                    new Vector3(1.6f, 1.6f, 1.6f));
            }
        }

        private Transform Child(string name, Vector3 local)
        {
            Transform child = transform.Find(name);
            if (child == null)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(transform, false);
                child = go.transform;
            }
            child.localPosition = local;
            return child;
        }

        private Transform Bone(string name)
        {
            return WeaponViewmodels.FindDeep(transform, name);
        }

        private TwoBoneIKConstraint Constraint(Transform rig, string name,
            string side, Transform target, Transform hint)
        {
            Transform holder = rig.Find(name);
            if (holder == null)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(rig, false);
                holder = go.transform;
            }
            TwoBoneIKConstraint ik = holder.GetComponent<TwoBoneIKConstraint>()
                ?? holder.gameObject.AddComponent<TwoBoneIKConstraint>();
            ik.data.root = Bone("Arm_" + side);
            ik.data.mid = Bone("Forearm_" + side);
            ik.data.tip = Bone("Hand_" + side);
            ik.data.target = target;
            ik.data.hint = hint;
            ik.data.targetPositionWeight = 1f;
            ik.data.targetRotationWeight = 1f;
            ik.data.hintWeight = 1f;
            ik.data.maintainTargetPositionOffset = false;
            ik.data.maintainTargetRotationOffset = false;
            ik.weight = 1f;
            return ik;
        }

        private void Start()
        {
            _rightRest = Rest(_rightFingers);
            _leftRest = Rest(_leftFingers);
            _rightHandRest = _rightHand != null
                ? _rightHand.localRotation : Quaternion.identity;
            _leftHandRest = _leftHand != null
                ? _leftHand.localRotation : Quaternion.identity;
            // Bone axes are the exporter's (Y down the bone), so an IK
            // target handed the socket's rotation twists the hand to an
            // arbitrary frame. Keep each hand's modelled rotation in
            // weapon space and aim the target with that instead.
            Quaternion inverse = Quaternion.Inverse(transform.rotation);
            _rightHandRestInWeapon = _rightHand != null
                ? inverse * _rightHand.rotation : Quaternion.identity;
            _leftHandRestInWeapon = _leftHand != null
                ? inverse * _leftHand.rotation : Quaternion.identity;
            RigBuilder builder = GetComponent<RigBuilder>();
            if (builder != null && !builder.graph.IsValid())
                _built = builder.Build();
            else
                _built = builder != null;
        }

        private static Quaternion[] Rest(Transform[] bones)
        {
            Quaternion[] rest = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                rest[i] = bones[i] != null
                    ? bones[i].localRotation : Quaternion.identity;
            return rest;
        }

        private void Update()
        {
            if (_viewmodels == null || _config == null ||
                _viewmodels.ActiveIndex < 0 ||
                (GameState.IsPaused && !_viewmodels.ViewerActive))
                return;
            int index = Mathf.Clamp(_viewmodels.ActiveIndex, 0,
                _config.Weapons.Length - 1);
            WeaponPresentationData weapon = _config.Weapons[index];
            ViewmodelPose pose = _viewmodels.CurrentPose;

            Transform grip = _viewmodels.CurrentSocket(
                WeaponViewmodels.SocketGrip);
            if (grip != null)
            {
                // Shoulders travel with the grip but never rotate with
                // the clip: an inspect roll or knife spin must move the
                // hands through IK, not swing both sleeves round the
                // camera. The parent is the viewmodel root, so this is
                // camera-stable.
                transform.position = grip.position;
                transform.rotation = transform.parent != null
                    ? transform.parent.rotation : Quaternion.identity;
            }
            Transform weaponRoot = _viewmodels.ActiveRoot;
            Quaternion weaponRotation = weaponRoot != null
                ? weaponRoot.rotation : transform.rotation;
            // WristEuler is weapon space, so tuning it does not depend
            // on the exporter bone frame. A clip that carries its own
            // hand orientation (knife flip / ring inspect) parts the
            // hand from the blade: undo the clip Euler the root was
            // given and apply HandEuler instead, so the sleeve stays
            // near-stable while the knife turns round the ring. The
            // 2026-12-16 r7 capture had the whole arm spinning with
            // the blade and filling the inspect frames.
            Quaternion rightRotation = weaponRotation;
            if (pose.HasHandEuler)
                rightRotation = _viewmodels.ActiveHandRotation;
            if (_rightTarget != null)
                _rightTarget.rotation = rightRotation *
                    Quaternion.Euler(weapon.RightPose.WristEuler) *
                    _rightHandRestInWeapon;
            if (_leftTarget != null)
                _leftTarget.rotation = weaponRotation *
                    Quaternion.Euler(weapon.LeftPose.WristEuler) *
                    _leftHandRestInWeapon;
            Place(_rightTarget, weapon.RightWristOffset, pose.RightIkWeight,
                new Vector3(0.34f, -0.62f, 0.05f), rightRotation);
            Place(_leftTarget, weapon.LeftWristOffset, pose.LeftIkWeight,
                new Vector3(-0.34f, -0.62f, 0.10f), weaponRotation);
            // Weight is expressed by parking the target, not by fading the
            // constraint into the rest pose: a faded knife left arm would
            // drift back into frame holding an invisible handguard.
            if (_rightIk != null)
                _rightIk.weight = 1f;
            if (_leftIk != null)
                _leftIk.weight = 1f;
            ApplyPose(_rightFingers, _rightRest, _rightHand, _rightHandRest,
                weapon.RightPose, pose.FingerOpen);
            ApplyPose(_leftFingers, _leftRest, _leftHand, _leftHandRest,
                weapon.LeftPose, 0f);
        }

        private void Place(Transform target, Vector3 wristOffset, float weight,
            Vector3 parkedLocal, Quaternion weaponRotation)
        {
            if (target == null)
                return;
            // Offsets are weapon space; the target's own rotation is now
            // the hand bone's frame and must not bend them.
            Vector3 wanted = target.position + weaponRotation * wristOffset;
            Vector3 parked = transform.TransformPoint(parkedLocal);
            target.position = Vector3.Lerp(parked, wanted,
                Mathf.Clamp01(weight));
        }

        private static void ApplyPose(Transform[] fingers, Quaternion[] rest,
            Transform hand, Quaternion handRest, FingerPoseData pose,
            float fingerOpen)
        {
            if (rest == null)
                return;
            // The hand bone itself belongs to the IK tip target (which
            // already carries WristEuler); writing its local rotation
            // here fought the constraint and left the hand up to 96
            // degrees off target in the 2026-12-16 runtime capture.
            for (int i = 0; i < fingers.Length; i++)
            {
                if (fingers[i] == null)
                    continue;
                Vector3 offset = pose.JointEulers != null &&
                    i < pose.JointEulers.Length ? pose.JointEulers[i] : Vector3.zero;
                // Opening uncurls from the modelled rest pose. The flex axis
                // is the bone's local X as exported; first Unity screenshots
                // must confirm the roll before anyone calls this finished.
                float open = Mathf.Clamp01(fingerOpen) *
                    (24f + (i % 3) * 16f) * (i < 3 ? 0.4f : 1f);
                fingers[i].localRotation = rest[i] *
                    Quaternion.Euler(offset - new Vector3(open, 0f, 0f));
            }
        }

        public bool RigBuilt { get { return _built; } }
    }
}
