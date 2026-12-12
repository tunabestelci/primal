using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Primal.Gameplay
{
    /// <summary>
    /// Birinci sahis Neandertal: yumusak ivmeli yurume/kosma, ziplama, yuzme,
    /// kafa sallanmasi, inis cokmesi, FOV ve kamera sarsintisi.
    /// Hiyerarsi: Player (CharacterController, yaw) > Head (pitch) > Camera (sallanma + sarsinti)
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PrimalPlayer : MonoBehaviour
    {
        public static readonly List<PrimalPlayer> All = new List<PrimalPlayer>();

        [Header("Baglantilar")]
        public Transform Head;
        public Camera Cam;

        [Header("Hareket")]
        public float WalkSpeed = 4.6f;
        public float SprintSpeed = 7.4f;
        public float SwimSpeed = 3.2f;
        public float CrouchSpeed = 2.3f;
        public float CrouchEyeHeight = 1.02f;
        public float GroundAccel = 11f;
        public float AirAccel = 2.5f;
        public float Gravity = 21f;
        public float JumpHeight = 1.15f;
        [Tooltip("Mizrak gerilirken hiz carpani (atici yazar)")]
        public float SpeedMultiplier = 1f;

        [Header("Bakis")]
        public float MouseSensitivity = 0.085f;
        public float EyeHeight = 1.62f;

        [Header("Kamera")]
        public float BaseFov = 74f;
        public float SprintFovAdd = 7f;
        [Tooltip("Atici tarafindan yazilan ek FOV (gerilince daralir)")]
        public float FovOffset;
        /// <summary>Govde egilmesi (atici / kasaplik yazar): kamera yerel konum ve aci eki.</summary>
        [System.NonSerialized] public Vector3 LeanPos, LeanEuler;
        /// <summary>Test kancasi (editor): WASD yerine hareket girdisi.</summary>
        [System.NonSerialized] public Vector2 DebugMove;
        [Tooltip("Les tasirken hiz carpani (PrimalCarry yazar)")]
        [System.NonSerialized] public float CarryMultiplier = 1f;

        [Header("Can")]
        public float MaxHealth = 100f;
        public float RegenDelay = 6f;
        public float RegenRate = 6f;
        public float Health { get; private set; }
        /// <summary>Bayildi (can 0): birkac saniye sonra baslangicta uyanir.</summary>
        public bool IsDown { get; private set; }
        float lastHurt = -100f, downUntil;
        Vector3 knock;
        public float BobAmount = 1f;
        public float ShakeMaxAngle = 5f;

        public Vector3 Velocity { get { return velocity; } }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsSwimming { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsMoving { get { return HorizontalSpeed > 0.4f; } }
        public bool IsMovingFast { get { return HorizontalSpeed > WalkSpeed + 0.5f; } }
        public float HorizontalSpeed { get; private set; }
        /// <summary>Hayvanlarin duydugu ses: durunca 0, comelince 0.3, yururken 1, kosarken 2.2.</summary>
        public float Noise
        {
            get
            {
                if (!IsMoving) return 0f;
                if (IsCrouching) return 0.3f;
                return IsSprinting ? 2.2f : 1f;
            }
        }
        /// <summary>Gorunurluk carpani: comelince hayvanlar daha zor fark eder.</summary>
        public float Visibility { get { return IsCrouching ? 0.45f : 1f; } }
        public bool InputActive { get { return Cursor.lockState == CursorLockMode.Locked; } }
        /// <summary>Son karedeki fare hareketi (silah salinimi icin).</summary>
        public Vector2 LookDelta { get; private set; }
        /// <summary>Adim fazi (radyan, her pi'de bir adim) ve yurume agirligi 0..1 (eller adima uysun diye).</summary>
        public float BobPhase { get { return bobPhase; } }
        /// <summary>Bas egimi (derece, + = asagi).</summary>
        public float Pitch { get { return pitch; } }
        public float BobWeight { get { return bobWeight; } }
        /// <summary>Inis cokmesi (eller de cokup geri gelsin).</summary>
        public float LandDip { get { return landDip; } }
        float groundedK;

        CharacterController cc;
        Vector3 velocity;
        float yaw, pitch;
        float lastGrounded = -10f, jumpPressed = -10f;
        float bobPhase, bobWeight;
        float landDip, landDipVel;
        float fovCurrent;
        float eyeCurrent = -1f;
        bool wasGrounded = true;
        float airMinVy;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (Cam == null) Cam = GetComponentInChildren<Camera>();
            if (Head == null && Cam != null) Head = Cam.transform.parent;
            yaw = transform.eulerAngles.y;
            fovCurrent = BaseFov;
            Health = MaxHealth;
        }

        void Start()
        {
            Lock(true);
        }

        /// <summary>Hayvan saldirisi: can kaybi, firlama, sarsinti, kirmizi ekran.</summary>
        public void TakeDamage(float amount, Vector3 push)
        {
            if (IsDown || amount <= 0f) return;
            Health -= amount;
            lastHurt = Time.time;
            knock += push;
            PrimalHud.Damage(amount / MaxHealth);
            PrimalFeel.Shake(Mathf.Clamp(0.25f + amount / 60f, 0.25f, 0.8f));
            PrimalSfx.Play2D(PrimalSfx.Id.Hurt, 0.7f, Random.Range(0.9f, 1.1f));
            if (Health <= 0f)
            {
                Health = 0f;
                IsDown = true;
                downUntil = Time.time + 4f;
                var carry = GetComponent<PrimalCarry>();
                if (carry != null) carry.Release(false);
                PrimalHud.Toast("Bayıldın!  Kampta uyanacaksın...", new Color(1f, 0.5f, 0.4f));
            }
        }

        void WakeUp()
        {
            IsDown = false;
            Health = MaxHealth * 0.6f;
            var spawn = GameObject.Find("PlayerSpawn");
            if (spawn != null) Teleport(spawn.transform.position + Vector3.up * 0.2f, transform.eulerAngles.y);
        }

        public void Lock(bool on)
        {
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            float dt = Time.deltaTime;

            // imlec kilidi
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Lock(false);
            else if (!InputActive && mouse != null && mouse.leftButton.wasPressedThisFrame) Lock(true);

            // ---- bakis (zaman olceginden bagimsiz: hitstop'ta da kamera doner)
            Vector2 look = Vector2.zero;
            if (InputActive && mouse != null) look = mouse.delta.ReadValue() * MouseSensitivity;
            LookDelta = look;
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -86f, 86f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // ---- giris
            Vector2 move = Vector2.zero;
            bool sprintKey = false, jumpKey = false, crouchKey = false;
            if (InputActive && kb != null)
            {
                if (kb.wKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed) move.y -= 1;
                if (kb.dKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed) move.x -= 1;
                sprintKey = kb.leftShiftKey.isPressed;
                jumpKey = kb.spaceKey.wasPressedThisFrame;
                crouchKey = kb.leftCtrlKey.isPressed || kb.cKey.isPressed;
            }
            if (DebugMove.sqrMagnitude > 0f) move = DebugMove;   // test kancasi (editor seritleri)
            if (move.sqrMagnitude > 1f) move.Normalize();
            if (jumpKey) jumpPressed = Time.time;

            // ---- su
            float feetY = transform.position.y;
            IsSwimming = feetY < PrimalWorld.WaterLevel - 1.15f;

            // comelme (kalkarken basin ustunde engel var mi?)
            bool wantCrouch = crouchKey && !IsSwimming;
            if (!wantCrouch && IsCrouching)
            {
                Vector3 bottom = transform.position + Vector3.up * (cc.radius + 0.05f);
                if (Physics.SphereCast(bottom, cc.radius * 0.9f, Vector3.up, out RaycastHit _, 1.75f - cc.radius, ~(1 << PrimalLayers.Player), QueryTriggerInteraction.Ignore))
                    wantCrouch = true;
            }
            IsCrouching = wantCrouch;
            cc.height = IsCrouching ? 1.15f : 1.8f;
            cc.center = new Vector3(0, cc.height * 0.5f, 0);

            IsSprinting = sprintKey && move.y > 0.1f && !IsSwimming && !IsCrouching;
            float speed = IsSwimming ? SwimSpeed : (IsCrouching ? CrouchSpeed : (IsSprinting ? SprintSpeed : WalkSpeed));
            speed *= SpeedMultiplier * CarryMultiplier;
            if (IsDown) { speed = 0f; move = Vector2.zero; }
            Vector3 wish = (transform.right * move.x + transform.forward * move.y) * speed;

            IsGrounded = cc.isGrounded;
            if (IsGrounded) lastGrounded = Time.time;

            Vector3 hv = new Vector3(velocity.x, 0, velocity.z);
            float accel = IsGrounded || IsSwimming ? GroundAccel : AirAccel;
            hv = Vector3.Lerp(hv, wish, 1f - Mathf.Exp(-accel * dt));

            float vy = velocity.y;
            if (IsSwimming)
            {
                // kafa su ustunde kalsin, hafif dalga
                float target = PrimalWorld.WaterLevel - 1.25f + Mathf.Sin(Time.time * 1.6f) * 0.06f;
                vy = Mathf.Lerp(vy, (target - feetY) * 3f, 1f - Mathf.Exp(-6f * dt));
            }
            else
            {
                if (IsGrounded && vy < 0f) vy = -3f; // yere yapisik kal (yokus asagi)
                vy -= Gravity * dt;
                bool canJump = Time.time - lastGrounded < 0.13f;
                if (canJump && Time.time - jumpPressed < 0.13f)
                {
                    vy = Mathf.Sqrt(2f * Gravity * JumpHeight);
                    jumpPressed = -10f;
                    lastGrounded = -10f;
                }
            }

            // darbe (hayvan vurdu): hizla sonen itki
            if (knock.sqrMagnitude > 0.01f)
            {
                hv += new Vector3(knock.x, 0, knock.z);
                if (knock.y > 0f) { vy = Mathf.Max(vy, knock.y); }
                knock = Vector3.zero;
            }
            velocity = new Vector3(hv.x, vy, hv.z);
            var flags = cc.Move(velocity * dt);
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0) velocity.y = 0;

            // ---- inis
            bool grounded = cc.isGrounded;
            if (!grounded) airMinVy = Mathf.Min(airMinVy, velocity.y);
            if (grounded && !wasGrounded)
            {
                float impact = Mathf.Clamp01((-airMinVy - 3f) / 12f);
                landDipVel -= impact * 2.2f;
                if (impact > 0.05f) PrimalSfx.Play(PrimalSfx.Id.Step, transform.position, 0.35f + impact * 0.5f, 0.8f);
                airMinVy = 0f;
            }
            wasGrounded = grounded;
            HorizontalSpeed = hv.magnitude;

            // can yenilenmesi / bayilma
            if (IsDown && Time.time > downUntil) WakeUp();
            if (!IsDown && Health < MaxHealth && Time.time - lastHurt > RegenDelay)
                Health = Mathf.Min(MaxHealth, Health + RegenRate * dt);
            PrimalHud.I.Health01 = Health / MaxHealth;

            UpdateCamera(dt, hv.magnitude, grounded);
        }

        void UpdateCamera(float dt, float hSpeed, bool grounded)
        {
            if (Head == null || Cam == null) return;
            float eyeTarget = IsDown ? 0.35f : (IsCrouching ? CrouchEyeHeight : EyeHeight);
            eyeCurrent = eyeCurrent < 0f ? eyeTarget : Mathf.Lerp(eyeCurrent, eyeTarget, 1f - Mathf.Exp(-12f * dt));
            Head.localPosition = new Vector3(0, eyeCurrent, 0);
            Head.localRotation = Quaternion.Euler(pitch, 0, 0);

            // kafa sallanmasi
            float moving = grounded && !IsSwimming ? Mathf.Clamp01(hSpeed / WalkSpeed) : 0f;
            bobWeight = Mathf.Lerp(bobWeight, moving, 1f - Mathf.Exp(-8f * dt));
            float prev = bobPhase;
            bobPhase += dt * Mathf.Lerp(7.5f, 10.5f, Mathf.InverseLerp(WalkSpeed, SprintSpeed, hSpeed)) * (moving > 0.05f ? 1f : 0f);
            // her adimda (faz pi'yi gecince) ayak sesi
            if (moving > 0.3f && Mathf.Floor(prev / Mathf.PI) != Mathf.Floor(bobPhase / Mathf.PI))
                PrimalSfx.Play(PrimalSfx.Id.Step, transform.position, IsSprinting ? 0.32f : (IsCrouching ? 0.07f : 0.2f), Random.Range(0.85f, 1.1f));

            float sprintK = IsSprinting ? 1.35f : 1f;
            Vector3 bob = new Vector3(Mathf.Cos(bobPhase) * 0.028f, Mathf.Abs(Mathf.Sin(bobPhase)) * 0.045f - 0.02f, 0) * bobWeight * BobAmount * sprintK;
            if (IsSwimming) bob.y += Mathf.Sin(Time.time * 1.6f) * 0.05f;

            // inis cokmesi (yay)
            landDipVel += (-landDip * 120f - landDipVel * 14f) * dt;
            landDip += landDipVel * dt;

            // sarsinti (gercek zamanli; hitstop'ta da titrer)
            float tr = PrimalFeel.I.Trauma;
            float s = tr * tr;
            float t = Time.unscaledTime * 28f;
            Vector3 shake = new Vector3(
                (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(4.7f, t) - 0.5f) * 2f,
                (Mathf.PerlinNoise(t, 9.1f) - 0.5f) * 2f) * ShakeMaxAngle * s;

            // yer titremesi (agir hayvan adimi / yigilan govde): yalniz ayaklar yerdeyken
            var feel = PrimalFeel.I;
            groundedK = Mathf.MoveTowards(groundedK, grounded && !IsSwimming ? 1f : 0f, dt * 8f);
            Vector3 gPos = Head.InverseTransformVector(feel.GroundShakePos) * groundedK;
            Vector3 gRot = feel.GroundShakeEuler * groundedK;

            Cam.transform.localPosition = bob + new Vector3(0, landDip * 0.12f, 0) + gPos + LeanPos;
            Cam.transform.localRotation = Quaternion.Euler(shake.x + landDip * -3f + gRot.x, shake.y + gRot.y, shake.z + Mathf.Cos(bobPhase) * 0.35f * bobWeight + gRot.z) * Quaternion.Euler(LeanEuler);

            float targetFov = BaseFov + (IsSprinting ? SprintFovAdd : 0f) + FovOffset;
            fovCurrent = Mathf.Lerp(fovCurrent, targetFov, 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime));
            Cam.fieldOfView = fovCurrent;
        }

        /// <summary>Oyuncuyu ani olarak bir yere tasir (dogma noktasi vb.).</summary>
        public void Teleport(Vector3 pos, float newYaw)
        {
            cc.enabled = false;
            transform.position = pos;
            cc.enabled = true;
            yaw = newYaw;
            pitch = 0;
            velocity = Vector3.zero;
        }
    }
}
