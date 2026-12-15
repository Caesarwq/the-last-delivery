using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Daniel'in modeli için kodla yapılan basit duruş ve yürüme hareketi.
    /// Mixamo animasyonları eklenene kadar T-pozda kalmasın diye kolları indirir, yürürken bacakları sallar.
    /// Her zaman: kafa hafif öne eğik ve yana yatık (rahatsız edici duruş); lookTarget varsa ona bakar.
    /// Animator'a bir Controller atanırsa (Mixamo animasyonları) bacak/kol hareketini animasyona bırakır,
    /// sadece kafa duruşunu ve bakışı ekler. Controller'da "Speed" adlı float parametre varsa yürüme hızını yazar.
    /// </summary>
    public class DanielPose : MonoBehaviour
    {
        public DanielNPC npc;
        [Tooltip("Kafanın yana yatma açısı.")]
        public float headTilt = 12f;
        [Tooltip("Kafanın öne eğilme açısı.")]
        public float headDown = 8f;
        public float armDownAngle = 72f;
        public float strideAngle = 26f;
        public float stepsPerMeter = 1.35f;

        Animator animator;
        Transform leftUpperArm, rightUpperArm, leftLowerArm, rightLowerArm;
        Transform leftUpperLeg, rightUpperLeg, leftLowerLeg, rightLowerLeg, neck, head;
        Transform[] bones;
        Quaternion[] bindRotations;
        float phase;
        Vector3 lookYawSmoothed;
        bool hasSpeedParam;

        void Start()
        {
            animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) { enabled = false; return; }

            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            head = animator.GetBoneTransform(HumanBodyBones.Head);

            bones = new[] { leftUpperArm, rightUpperArm, leftLowerArm, rightLowerArm, leftUpperLeg, rightUpperLeg, leftLowerLeg, rightLowerLeg, neck, head };
            bindRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null) bindRotations[i] = bones[i].localRotation;

            if (animator.runtimeAnimatorController != null)
                foreach (var p in animator.parameters)
                    if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) hasSpeedParam = true;
        }

        void LateUpdate()
        {
            float speed = npc != null ? npc.CurrentSpeed : 0f;
            bool animated = animator.runtimeAnimatorController != null;
            if (hasSpeedParam) animator.SetFloat("Speed", speed);

            Transform root = transform;
            Vector3 forward = root.forward, right = root.right, up = root.up;

            if (!animated)
            {
                // Her karede bağlama pozuna dön, sonra üstüne ekle.
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) bones[i].localRotation = bindRotations[i];

                phase += speed * stepsPerMeter * Mathf.PI * Time.deltaTime;
                float swing = speed > 0.05f ? Mathf.Sin(phase) : 0f;
                float amount = Mathf.Clamp01(speed / 1.2f);

                // Kollar aşağı (T-pozdan), yürürken bacaklara ters sallanır.
                Rotate(leftUpperArm, forward, armDownAngle);
                Rotate(rightUpperArm, forward, -armDownAngle);
                Rotate(leftUpperArm, right, swing * 14f * amount);
                Rotate(rightUpperArm, right, -swing * 14f * amount);
                Rotate(leftLowerArm, right, -10f);
                Rotate(rightLowerArm, right, -10f);

                // Bacaklar
                Rotate(leftUpperLeg, right, -swing * strideAngle * amount);
                Rotate(rightUpperLeg, right, swing * strideAngle * amount);
                Rotate(leftLowerLeg, right, Mathf.Max(0f, swing) * 38f * amount);
                Rotate(rightLowerLeg, right, Mathf.Max(0f, -swing) * 38f * amount);
            }

            // Kafa: hafif öne eğik, yana yatık. Hedef varsa ona döner (en fazla 60 derece).
            float yaw = 0f, pitch = 0f;
            if (npc != null && npc.lookTarget != null && head != null)
            {
                Vector3 toTarget = npc.lookTarget.position - head.position;
                Vector3 local = root.InverseTransformDirection(toTarget);
                yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -60f, 60f);
                pitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -25f, 25f);
            }
            lookYawSmoothed = Vector3.Lerp(lookYawSmoothed, new Vector3(yaw, pitch, 0f), 1f - Mathf.Exp(-4f * Time.deltaTime));

            Rotate(neck, up, lookYawSmoothed.x * 0.5f);
            Rotate(head, up, lookYawSmoothed.x * 0.5f);
            Rotate(head, right, headDown + lookYawSmoothed.y);
            Rotate(head, forward, headTilt);
        }

        static void Rotate(Transform bone, Vector3 worldAxis, float degrees)
        {
            if (bone == null || Mathf.Approximately(degrees, 0f)) return;
            bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }
    }
}
