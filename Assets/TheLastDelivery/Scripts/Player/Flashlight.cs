using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// F tuşuyla açılıp kapanan fener. Kamerayı biraz gecikmeyle takip eder, böylece elde tutuluyormuş gibi sallanır.
    /// Bu nesne kameranın çocuğu olmalı ve üzerinde bir Spot Light bulunmalı.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class Flashlight : MonoBehaviour
    {
        public bool startOn = false;
        [Tooltip("Büyüdükçe fener kamerayı daha sıkı takip eder.")]
        public float followSpeed = 12f;
        public AudioClip clickSound;

        public bool IsOn => lightSource != null && lightSource.enabled;

        Light lightSource;
        AudioSource audioSource;
        Quaternion smoothedRotation;

        void Awake()
        {
            lightSource = GetComponent<Light>();
            audioSource = GetComponent<AudioSource>();
            lightSource.enabled = startOn;
        }

        void OnEnable()
        {
            smoothedRotation = transform.parent != null ? transform.parent.rotation : transform.rotation;
        }

        void Update()
        {
            if (GameInput.FlashlightPressed()) Toggle();
        }

        void LateUpdate()
        {
            if (transform.parent == null) return;
            float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            smoothedRotation = Quaternion.Slerp(smoothedRotation, transform.parent.rotation, t);
            transform.rotation = smoothedRotation;
        }

        public void Toggle() => SetOn(!IsOn);

        public void SetOn(bool on, bool playSound = true)
        {
            if (lightSource.enabled == on) return;
            lightSource.enabled = on;
            if (playSound && audioSource != null) audioSource.PlayOneShot(clickSound != null ? clickSound : ProceduralSounds.Click);
        }
    }
}
