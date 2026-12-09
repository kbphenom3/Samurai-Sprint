using TMPro;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// AI rival that drives a WaypointPath. Its pace comes from the road ahead: it measures each
    /// corner's radius, works out the grip-limited speed (v = sqrt(mu*g*r)) and brakes in time using
    /// v² = v_corner² + 2·a·d. How much of that grip it dares to use, how late it brakes, how often it
    /// runs wide, whether it blocks and when it fires nitrous come from the difficulty (Settings) and
    /// the rival's personality (DriverProfile). Optional catch-up is applied on top.
    /// It also looks ahead for obstacles (barriers, other cars) with overlap boxes, picking the
    /// nearest free lane and steering into it smoothly.
    /// Lane changes are damped and committed to for a moment (no twitching side to side), the car
    /// yaws into its lane changes, and rivals physically bump each other: two rivals never overlap –
    /// the one behind is held back and both are shoved apart sideways.
    /// Needs a Racer component (isPlayer = false) and a Rigidbody (made kinematic here).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class AIRacer : MonoBehaviour
    {
        [SerializeField] WaypointPath path;

        [Header("Driving")]
        [Tooltip("Preferred sideways offset from the racing line.")]
        [SerializeField] float laneOffset = 0f;
        [SerializeField] float heightOffset = 0f;

        [Header("Obstacle avoidance")]
        [Tooltip("Half the drivable road width, in metres.")]
        [SerializeField] float roadHalfWidth = 8f;
        [SerializeField] float[] probeDistances = { 5f, 10f, 16f, 22f };
        [SerializeField] Vector3 probeHalfExtents = new Vector3(1.1f, 0.5f, 1.6f);
        [Tooltip("How fast the car can move sideways when changing lane (m/s).")]
        [SerializeField] float laneChangeSpeed = 3.5f;
        [SerializeField] float laneChangeSmoothTime = 0.7f;
        [Tooltip("After picking a new lane, keep it at least this long unless it gets blocked.")]
        [SerializeField] float laneHoldTime = 1.2f;
        [SerializeField] float replanInterval = 0.2f;

        [Header("Rival contact")]
        [SerializeField] float carLength = 4.6f;
        [SerializeField] float carWidth = 2.05f;

        [Header("Cornering model")]
        [Tooltip("Tyre grip coefficient used for the corner-speed estimate.")]
        [SerializeField] float gripMu = 1.3f;
        [SerializeField] float radiusChord = 8f;

        [Header("Nitrous")]
        [SerializeField] float nosBoost = 0.15f;
        [SerializeField] float nosRefillPerSecond = 0.06f;

        public DriverProfile Profile { get; private set; }
        public bool NosActive => nosOn;
        public float Speed => speed;
        /// <summary>Distance driven along the path (wraps on loops).</summary>
        public float PathDistance => path != null && path.Loop ? Mathf.Repeat(distance, Mathf.Max(1f, path.Length)) : distance;

        static readonly Collider[] hits = new Collider[16];
        static readonly System.Collections.Generic.List<AIRacer> all = new System.Collections.Generic.List<AIRacer>();

        Rigidbody body;
        Racer racer;
        Racer player;
        float distance;
        float speed;
        bool driving;
        float currentOffset;
        float targetOffset;
        bool blocked;
        float replanTimer;
        float offsetVelocity;
        float laneHold;

        AIDifficulty diff;
        float topSpeed, accel, brakeDecel, gripUse, mu;
        float cornerTurn;
        int scanTimer; float scanTop, scanLimit; bool scanCorner; float scanTurn;   // sign of the corner ahead (+ = right-hander), 0 on a straight
        bool inCorner;
        float mistakeTimer, mistakeSide;
        float defendOffset; bool defending;
        float nosTank, nosHold; bool nosOn;
        float raceLength = 1f;
        float startDistance = float.NaN;
        ParticleSystem[] flames;
        TextMeshPro nameTag;
        float driveTime;
        float evasiveTimer, hitCooldown;
        Vector3 lastDir = Vector3.forward, lastRight = Vector3.right;
        static readonly Collider[] bodyHits = new Collider[16];

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            racer = GetComponent<Racer>();
            currentOffset = targetOffset = laneOffset;
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void Start()
        {
            if (path != null) distance = path.ClosestDistance(transform.position);
            var race = RaceController.Current;
            if (race != null) player = race.Player;

            // personality: the touge boss leads the pack on the pass, otherwise the roster by grid slot
            bool touge = path != null && !path.Loop;
            int slot = 0;
            if (racer != null)
            {
                string digits = System.Text.RegularExpressions.Regex.Match(racer.displayName ?? "", @"\d+").Value;
                if (int.TryParse(digits, out int n)) slot = n - 1;
            }
            Profile = touge && slot == 0 ? DriverProfile.Veteran : DriverProfile.Roster[Mathf.Abs(slot) % DriverProfile.Roster.Length];
            if (racer != null) racer.displayName = Profile.name;

            diff = AIDifficulty.Current;
            ApplySkill();
            nosTank = Profile.nitrous;
            int laps = race != null ? Mathf.Max(1, race.Laps) : 1;
            raceLength = path != null ? Mathf.Max(1f, path.Length * (path.Loop ? laps : 1)) : 1f;
            BuildFlames();
            BuildNameTag();
        }

        float Progress01 => float.IsNaN(startDistance) ? 0f : Mathf.Clamp01((distance - startDistance) / raceLength);

        void ApplySkill()
        {
            // harder rivals bring a car built to the player's level (never slower than the base car)
            AIDifficulty.PlayerBuild(out float playerTop, out float playerAccel, out float tyres);
            float matchedTop = Mathf.Max(diff.topSpeed, playerTop * 0.97f);
            float carPace = TryGetComponent(out RivalBody rb) ? rb.Pace : 1f;
            topSpeed = Mathf.Lerp(diff.topSpeed, matchedTop, diff.matchPlayer) * Profile.pace * carPace;
            accel = diff.accel + playerAccel * 0.55f * diff.matchPlayer;
            brakeDecel = (diff.brakeDecel + 2.5f * tyres * diff.matchPlayer) * Profile.braking;
            gripUse = Mathf.Min(1f, diff.gripUse * Profile.cornering);
            mu = (diff.gripMu > 0f ? diff.gripMu : gripMu) * (1f + 0.25f * tyres * diff.matchPlayer);
            replanInterval = diff.reaction;
        }

        public void SetDriving(bool on)
        {
            driving = on;
            if (!on) speed = 0f;
            var race = RaceController.Current;
            if (on && float.IsNaN(startDistance)) startDistance = distance;
            if (on && path != null && race != null)
                raceLength = Mathf.Max(1f, path.Length * (path.Loop ? Mathf.Max(1, race.Laps) : 1));
            if (racer != null) racer.SpeedOverride = speed;
        }

        void FixedUpdate()
        {
            if (!driving || path == null || path.Length <= 0f) return;
            float dt = Time.fixedDeltaTime;

            replanTimer -= dt;
            if (replanTimer <= 0f)
            {
                replanTimer = replanInterval;
                PlanLane();
            }
            laneHold -= dt;
            evasiveTimer -= dt; hitCooldown -= dt; driveTime += dt;
            bool evasive = evasiveTimer > 0f;   // dodging something in our lane: swerve harder
            currentOffset = Mathf.SmoothDamp(currentOffset, targetOffset, ref offsetVelocity,
                evasive ? laneChangeSmoothTime * 0.45f : laneChangeSmoothTime,
                evasive ? laneChangeSpeed * 2.4f : laneChangeSpeed, dt);

            float playerGap = 0f;   // > 0: the player is ahead of us
            if (player != null) playerGap = path.SignedGap(distance, path.PlayerDistance(player.transform));
            lastGap = playerGap;

            float top = topSpeed * (nosOn ? 1f + nosBoost : 1f);
            // drafting: tucked in close behind the player it pulls a little extra
            if (playerGap > 3f && playerGap < 30f && diff.slipstream > 0f) top *= 1f + diff.slipstream * (1f - playerGap / 30f);
            // the road ahead barely changes between steps: rescan every third one
            if (--scanTimer <= 0 || Mathf.Abs(top - scanTop) > 0.5f)
            {
                scanTimer = 3; scanTop = top;
                scanLimit = SpeedLimitAhead(top, out scanCorner, out scanTurn);
            }
            float cornerLimit = scanLimit;
            bool cornerAhead = scanCorner; float turnSign = scanTurn;
            cornerTurn = cornerAhead ? turnSign : 0f;

            // a fresh corner: maybe this is the one it gets wrong (runs wide, lifts)
            if (cornerAhead && !inCorner && Random.value < diff.mistakeChance * (1.3f - Profile.consistency))
            {
                mistakeTimer = 1.4f;
                mistakeSide = -turnSign;   // towards the outside of the bend
            }
            inCorner = cornerAhead;
            mistakeTimer -= dt;
            if (mistakeTimer > 0f) cornerLimit *= 0.86f;

            UpdateNitrous(dt, cornerLimit >= top * 0.97f, playerGap);

            float target = Mathf.Min(top, cornerLimit);
            target *= AIDifficulty.CatchUp(playerGap, Progress01);
            if (blocked) target *= 0.35f;   // nowhere to go: brake and wait for a gap

            float rate = target > speed ? accel * (nosOn ? 1.6f : 1f) : brakeDecel * 1.15f;
            if (blocked) rate = accel * 2f;
            speed = Mathf.MoveTowards(speed, target, rate * dt);
            distance += speed * dt;
            ResolveRivalContacts();
            if (racer != null) racer.SpeedOverride = speed;

            Vector3 dir = path.GetDirection(distance);
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 pos = path.GetPoint(distance) + right * currentOffset + Vector3.up * heightOffset;
            if (ResolveObstacles(ref pos, dir, right))
                pos = path.GetPoint(distance) + right * currentOffset + Vector3.up * heightOffset;
            lastDir = dir; lastRight = right;

            // nose points where the car is actually going: along the road plus its sideways drift
            Vector3 heading = dir + right * (offsetVelocity / Mathf.Max(speed, 6f));
            body.MovePosition(pos);
            body.MoveRotation(Quaternion.LookRotation(heading.normalized, Vector3.up));
        }

        /// <summary>
        /// Rival-to-rival contact. Kinematic cars don't collide by themselves, so overlaps are
        /// resolved here in path space: the car behind can't drive into the one ahead (it's held at
        /// a car length and loses a little speed), and cars side by side are pushed apart.
        /// </summary>
        void ResolveRivalContacts()
        {
            float maxOff = Mathf.Max(0f, roadHalfWidth - 1.1f);
            foreach (var other in all)
            {
                if (other == this || !other.driving || other.path != path) continue;
                float gap = path.SignedGap(distance, other.distance);          // > 0: other is ahead
                float lat = other.currentOffset - currentOffset;
                if (Mathf.Abs(gap) >= carLength || Mathf.Abs(lat) >= carWidth) continue;

                float overlapLat = carWidth - Mathf.Abs(lat);
                if (gap >= 0f && gap > carLength * 0.55f)
                {
                    // rear-ending: stay a car length behind and scrub speed
                    distance -= carLength - gap;
                    speed = Mathf.Min(speed, other.speed * 0.97f);
                    currentOffset -= Mathf.Sign(lat == 0f ? 1f : lat) * overlapLat * 0.15f;
                }
                else
                {
                    // side by side: shove apart (each car moves itself half way)
                    float push = overlapLat * 0.5f * (lat >= 0f ? -1f : 1f);
                    currentOffset += push;
                    offsetVelocity += push * 4f;
                    if (gap < 0f) speed *= 0.995f;
                }
                currentOffset = Mathf.Clamp(currentOffset, -maxOff, maxOff);
            }
        }

        /// <summary>
        /// Tries lanes in order of closeness to the preferred lane (then to the current one) and
        /// keeps the first one whose probe boxes ahead are all clear.
        /// </summary>
        void PlanLane()
        {
            float maxOff = Mathf.Max(0f, roadHalfWidth - probeHalfExtents.x - 0.3f);
            float want = laneOffset;
            UpdateDefending();
            if (defending) want = defendOffset;
            if (mistakeTimer > 0f) want += mistakeSide * 2f;
            // racing line: skilled drivers move to the inside for the apex
            else if (!defending && cornerTurn != 0f && diff.lineSkill > 0f) want += cornerTurn * maxOff * 0.55f * diff.lineSkill;
            float preferred = Mathf.Clamp(want, -maxOff, maxOff);

            bool currentClear = LaneClear(targetOffset);
            if (currentClear && (laneHold > 0f || Mathf.Abs(targetOffset - preferred) < 0.5f))
            {
                blocked = false;   // committed to this lane for now, or already where it wants to be
                return;
            }
            if (currentClear && LaneClear(preferred))
            {
                if (Mathf.Abs(targetOffset - preferred) > 0.5f) laneHold = laneHoldTime;
                targetOffset = preferred;
                blocked = false;
                return;
            }

            if (!currentClear) evasiveTimer = 0.8f;
            // candidate lanes, cheapest first: the first clear one is the answer (no need to probe them all)
            int count = 0;
            for (float o = -maxOff; o <= maxOff + 0.01f && count < laneBuf.Length; o += 1f)
            {
                laneBuf[count] = o;
                laneCost[count] = Mathf.Abs(o - preferred) + 0.5f * Mathf.Abs(o - currentOffset);
                count++;
            }
            System.Array.Sort(laneCost, laneBuf, 0, count);
            float best = float.NaN;
            for (int k = 0; k < count; k++)
                if (LaneClear(laneBuf[k])) { best = laneBuf[k]; break; }

            blocked = float.IsNaN(best);
            if (!blocked)
            {
                if (Mathf.Abs(best - targetOffset) > 0.5f) laneHold = laneHoldTime;
                targetOffset = best;
            }
        }

        static readonly float[] laneBuf = new float[32], laneCost = new float[32];
        static readonly System.Collections.Generic.Dictionary<Collider, int> colliderKind = new System.Collections.Generic.Dictionary<Collider, int>();

        /// <summary>0 = ignore, 1 = barrier, 2 = car (cached per collider: no GetComponentInParent every probe).</summary>
        static int Kind(Collider c)
        {
            if (colliderKind.TryGetValue(c, out int k)) return k;
            k = c.GetComponentInParent<TrackBarrier>() != null ? 1
              : c.attachedRigidbody != null && c.attachedRigidbody.GetComponentInParent<Racer>() != null ? 2 : 0;
            if (colliderKind.Count > 4096) colliderKind.Clear();
            colliderKind[c] = k;
            return k;
        }

        bool LaneClear(float offset)
        {
            // look further ahead the faster we go (~1.3 s of travel at speed)
            float reach = Mathf.Max(1f, speed / 16f);
            foreach (float d0 in probeDistances)
            {
                float at = distance + d0 * reach;
                Vector3 dir = path.GetDirection(at);
                Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                Vector3 centre = path.GetPoint(at) + right * offset + Vector3.up * (0.7f + heightOffset);
                int n = Physics.OverlapBoxNonAlloc(centre, probeHalfExtents, hits,
                    Quaternion.LookRotation(dir, Vector3.up), ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var c = hits[i];
                    if (c == null || c.attachedRigidbody == body) continue;   // ourselves
                    if (Kind(c) != 0) return false;
                }
            }
            return true;
        }

        /// <summary>Current world velocity (for bumps with the player).</summary>
        public Vector3 Velocity => lastDir * speed + lastRight * offsetVelocity;

        /// <summary>
        /// The player hit us: take part of the impulse – a shove from behind adds speed, a side swipe
        /// knocks us sideways (and makes us hold that line for a moment).
        /// </summary>
        public void Bump(Vector3 impulse)
        {
            float along = Vector3.Dot(impulse, lastDir);
            float side = Vector3.Dot(impulse, lastRight);
            speed = Mathf.Max(0f, speed + along);
            float maxOff = Mathf.Max(0f, roadHalfWidth - 1.1f);
            currentOffset = Mathf.Clamp(currentOffset + side * 0.18f, -maxOff, maxOff);
            offsetVelocity += side * 0.8f;
            targetOffset = Mathf.Clamp(currentOffset + side * 0.25f, -maxOff, maxOff);
            laneHold = 0.8f;
        }

        /// <summary>
        /// Rivals are kinematic, so nothing stops them physically: check our own body against the
        /// road obstacles each step. Touching one costs a lot of speed and shoves us off it, so
        /// they can't ghost through barriers any more.
        /// </summary>
        bool ResolveObstacles(ref Vector3 pos, Vector3 dir, Vector3 right)
        {
            var rot = Quaternion.LookRotation(dir, Vector3.up);
            int n = Physics.OverlapBoxNonAlloc(pos + Vector3.up * 0.7f, new Vector3(carWidth * 0.46f, 0.5f, carLength * 0.47f),
                bodyHits, rot, ~0, QueryTriggerInteraction.Ignore);
            bool moved = false;
            Vector3 roadPoint = path.GetPoint(distance);
            float maxOff = Mathf.Max(0f, roadHalfWidth - 1.1f);
            for (int i = 0; i < n; i++)
            {
                var c = bodyHits[i];
                if (c.attachedRigidbody == body || c is MeshCollider) continue;     // ourselves / the long wall meshes
                if (Kind(c) != 1) continue;
                Vector3 b = c.bounds.center;
                float obsLat = Vector3.Dot(b - roadPoint, right);
                float away = currentOffset - obsLat;
                float sign = Mathf.Abs(away) > 0.05f ? Mathf.Sign(away) : -Mathf.Sign(obsLat == 0f ? 1f : obsLat);
                currentOffset = Mathf.Clamp(currentOffset + sign * 0.35f, -maxOff, maxOff);
                targetOffset = Mathf.Clamp(currentOffset + sign * 2.5f, -maxOff, maxOff);
                offsetVelocity = sign * laneChangeSpeed;
                laneHold = 1f; evasiveTimer = 0.6f;
                if (Vector3.Dot(b - pos, dir) > 0f) distance -= 0.25f;              // it's in front of us: don't drive into it
                if (hitCooldown <= 0f)
                {
                    speed *= 0.5f;                                                   // proper hit
                    hitCooldown = 0.6f;
                    if (player != null && (player.transform.position - pos).sqrMagnitude < 40f * 40f)
                        Sfx.Play("wallhit", 0.5f);
                }
                moved = true;
            }
            return moved;
        }

        /// <summary>
        /// Highest speed we can carry now and still make every corner in braking range:
        /// min over the road ahead of sqrt(v_corner² + 2·a·d), v_corner = sqrt(mu·g·r·gripUse).
        /// </summary>
        float SpeedLimitAhead(float top, out bool cornerAhead, out float turnSign)
        {
            cornerAhead = false; turnSign = 0f;
            float look = Mathf.Min(170f, speed * speed / (2f * brakeDecel) + 25f);
            float limit = top;
            float tightest = float.MaxValue;
            for (float d = 0f; d <= look; d += 4f)
            {
                float at = distance + d;
                Vector3 a = path.GetDirection(at), b = path.GetDirection(at + radiusChord);
                float ang = Vector3.Angle(a, b) * Mathf.Deg2Rad;
                if (ang < 0.004f) continue;
                float r = radiusChord / ang;
                // a good line (wide in, apex, wide out) straightens the corner out
                float rLine = r * (1f + 0.3f * diff.lineSkill * Mathf.Clamp01(roadHalfWidth * 2f / Mathf.Max(8f, r)) * 2f);
                float vc = Mathf.Sqrt(mu * 9.81f * rLine * gripUse);
                float allowed = Mathf.Sqrt(vc * vc + 2f * brakeDecel * d);
                if (allowed < limit) limit = allowed;
                if (d <= 40f && r < 90f && r < tightest)
                {
                    tightest = r; cornerAhead = true;
                    turnSign = Mathf.Sign(Vector3.Cross(a, b).y);   // + = right-hander
                }
            }
            return limit;
        }

        /// <summary>Aggressive rivals move over to cover the player's line when the player closes in behind.</summary>
        void UpdateDefending()
        {
            defending = false;
            if (player == null) return;
            float skill = Profile.aggression * diff.tactics;
            if (skill < 0.25f) return;
            float pd = path.PlayerDistance(player.transform);
            float gap = path.SignedGap(distance, pd);           // < 0: player behind
            if (gap > -4f || gap < -24f) return;
            Vector3 dir = path.GetDirection(pd);
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            float playerLat = Vector3.Dot(player.transform.position - path.GetPoint(pd), right);
            defendOffset = Mathf.Lerp(laneOffset, playerLat, 0.35f + 0.4f * skill);
            defending = true;
        }

        /// <summary>
        /// Nitrous: only on a straight. Skilled rivals save it to pass, to defend, or for the final
        /// push; easy ones just fire it when they feel like it.
        /// </summary>
        void UpdateNitrous(float dt, bool straight, float playerGap)
        {
            if (Profile.nitrous <= 0f) return;
            nosHold -= dt;
            if (nosOn)
            {
                nosTank -= dt / 5f;
                if (nosTank <= 0f || (!straight && nosHold <= 0f)) { nosOn = false; nosTank = Mathf.Max(0f, nosTank); }
            }
            else
            {
                nosTank = Mathf.Min(Profile.nitrous, nosTank + nosRefillPerSecond * dt);
                if (straight && speed > 18f && nosTank > 0.25f)
                {
                    float progress = Progress01;
                    bool battle = Mathf.Abs(playerGap) < 35f;
                    bool finalPush = progress > 0.85f;
                    float urge = diff.tactics * ((battle ? 0.9f : 0f) + (finalPush ? 1f : 0f))
                               + (1f - diff.tactics) * 0.25f + Profile.nitrous * 0.1f;
                    if (Random.value < urge * dt) { nosOn = true; nosHold = 1.5f; }
                }
            }
            if (flames != null)
                foreach (var f in flames)
                {
                    if (f == null) continue;
                    var em = f.emission; em.rateOverTime = nosOn ? 90f : 0f;
                }
        }

        /// <summary>Floating driver name over the car (visible from 6 to 70 m away).</summary>
        void BuildNameTag()
        {
            var go = new GameObject("NameTag");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            nameTag = go.AddComponent<TextMeshPro>();
            var uiFont = FindFirstObjectByType<TextMeshProUGUI>(FindObjectsInactive.Include);
            if (uiFont != null && uiFont.font != null) nameTag.font = uiFont.font;
            nameTag.text = Profile.name;
            nameTag.fontSize = 6f;
            nameTag.alignment = TextAlignmentOptions.Center;
            nameTag.color = new Color(1f, 0.25f, 0.25f, 0.9f);
            nameTag.rectTransform.sizeDelta = new Vector2(8f, 3f);
            nameTag.richText = true;
            nameTag.textWrappingMode = TextWrappingModes.NoWrap;
        }

        float tagTimer;
        float lastGap;   // > 0: the player is ahead of us (metres along the road)

        void LateUpdate()
        {
            if (nameTag == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 to = nameTag.transform.position - cam.transform.position;
            float d = to.magnitude;
            float a = Mathf.InverseLerp(6f, 10f, d) * (1f - Mathf.InverseLerp(55f, 70f, d))
                    * Mathf.Clamp01((driveTime - 2.5f) / 1f);   // hidden on the grid, fades in once the pack spreads out
            bool show = a > 0.01f && Vector3.Dot(to, cam.transform.forward) > 0f;
            if (nameTag.enabled != show) nameTag.enabled = show;   // off-screen / out of range: no text mesh work at all
            if (!show) return;
            nameTag.transform.rotation = Quaternion.LookRotation(to, Vector3.up);
            // name + time gap to you, refreshed a few times a second
            tagTimer -= Time.deltaTime;
            if (tagTimer <= 0f)
            {
                tagTimer = 0.25f;
                float secs = Mathf.Abs(lastGap) / Mathf.Max(8f, speed);
                string gap = lastGap > 0f ? $"<color=#7CFF9A>-{secs:0.0}s</color>" : $"<color=#FFD54A>+{secs:0.0}s</color>";
                nameTag.text = d < 40f && driving ? $"{Profile.name}\n<size=70%>{gap}</size>" : Profile.name;
            }
            var c = nameTag.color; c.a = 0.9f * a; nameTag.color = c;
            nameTag.transform.localScale = Vector3.one * Mathf.Lerp(1f, 2.2f, Mathf.InverseLerp(10f, 60f, d));
        }

        /// <summary>Two blue flames at the back bumper, using the player's nitrous material.</summary>
        void BuildFlames()
        {
            var nc = FindFirstObjectByType<NitrousController>();
            var mat = nc != null ? nc.AdditiveMaterial : null;
            if (mat == null) return;
            var bounds = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            Vector3 local = transform.InverseTransformPoint(bounds.center);
            float back = any ? -Mathf.Abs(transform.InverseTransformVector(bounds.extents).z) : -2.2f;
            flames = new ParticleSystem[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("NOS_Flame");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3((i == 0 ? -0.45f : 0.45f), 0.35f, local.z + back);
                go.transform.localRotation = Quaternion.LookRotation(Vector3.back);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true; main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
                main.startSpeed = 9f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
                main.startColor = new Color(0.55f, 0.7f, 1f);
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                var em = ps.emission; em.rateOverTime = 0f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 5f; sh.radius = 0.04f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.45f, 0.3f, 1f), 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var pr = go.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = mat;
                pr.renderMode = ParticleSystemRenderMode.Stretch;
                pr.velocityScale = 0.03f; pr.lengthScale = 1.5f;
                ps.Play();
                flames[i] = ps;
            }
        }

        void OnDrawGizmosSelected()
        {
            if (path == null || !Application.isPlaying) return;
            Gizmos.color = blocked ? Color.red : Color.green;
            foreach (float d in probeDistances)
            {
                float at = distance + d;
                Vector3 dir = path.GetDirection(at);
                Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                Gizmos.DrawWireCube(path.GetPoint(at) + right * targetOffset + Vector3.up * 0.7f, probeHalfExtents * 2f);
            }
        }
    }
}
