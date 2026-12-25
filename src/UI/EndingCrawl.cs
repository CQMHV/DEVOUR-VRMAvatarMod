// SPDX-License-Identifier: AGPL-3.0-only
using Pathfinding;
using UnityEngine;

namespace Devour.VRMAvatarMod.UI;

// These actors are not animated by the director. The native signal sets the
// locomotion parameters and destination. Step RichAI on the preview clock,
// since the additive physics scene never advances Rigidbody.MovePosition.
internal sealed class EndingCrawl
{
    private readonly Action start;
    private readonly float cue;
    private readonly Walker[] walkers;
    private bool started;
    private float last;

    internal static IEnumerable<EndingCrawl> Prepare(GameObject scene, Ending ending, int players, EndingSignals signals)
    {
        if (!ending.NeedsNavigation) yield break;
        float Arrival(int index) => ending.ArrivalSignal(index) is { } method ? signals[method] : 0;
        if (ending.HasCrawl)
        {
            yield return Create(scene, ending, Arrival(0));
            yield break;
        }
        var nodes = scene.GetComponentsInChildren<Transform>(true);
        Transform Node(string name) => nodes.First(t => t.name == name);
        if (ending.Map == Target.Nathan)
        {
            var farm = scene.GetComponentInChildren<SlaughterhouseBoarEndingController>(true);
            for (int i = 0; i < farm.boars.Length; i++)
            {
                var boar = farm.boars[i];
                bool included = i < ending.ArrivalCount(farm.boars.Length, players);
                boar.SetActive(included);
                if (!included) continue;
                yield return new(Arrival(i), new Walker(boar,
                    Node(boar.name + " Destination"), Node(boar.name + " Target"),
                    3, .1f, farm.bloodEffects[i]));
            }
        }
        else if (ending.Map == Target.Zara)
        {
            var inn = scene.GetComponentInChildren<InnWinEndingController>(true);
            var target = Node("AzazelZaraSpider");
            for (int i = 0; i < inn.spiders.Length; i++)
                yield return new(Arrival(i), new Walker(inn.spiders[i], target, target, 1.5f, .4f));
        }
        else if (ending.Map == Target.Anna)
        {
            var cage = scene.GetComponentInChildren<FailEnding2Controller>(true);
            yield return new(Arrival(0), new Walker(cage.anna, cage.cageDestination, cage.cageDoorHolder, 0, .2f));
        }
        else
        {
            var morgue = scene.GetComponentInChildren<AsylumMorgueEndingController>(true);
            yield return new(Arrival(0), new Walker(morgue.azazel,
                Node("End Of Lockers Destination"), morgue.endOfVCamTrack, 2, .2f));
        }
    }

    private EndingCrawl(float cue, Walker actor)
    {
        this.cue = cue;
        walkers = [actor];
    }

    private static EndingCrawl Create(GameObject scene, Ending ending, float cue)
    {
        if (ending.Map == Target.Anna)
        {
            var farm = scene.GetComponentInChildren<FailEnding3Controller>(true);
            return new(cue, farm.demons, farm.DemonsCrawlToPlayers);
        }
        var cave = scene.GetComponentInChildren<InnCaveEndingController>(true);
        return new(cue, cave.spiders, cave.SpidersCrawlToPlayers);
    }

    private EndingCrawl(float cue, IEnumerable<GameObject> actors, Action start)
    {
        this.cue = cue;
        this.start = start;
        walkers = actors.Select(actor => new Walker(actor)).ToArray();
    }

    internal void Evaluate(float time)
    {
        if (time < last)
        {
            foreach (var walker in walkers) walker.Reset();
            started = false;
        }
        last = time;
        if (!started && time >= cue)
        {
            foreach (var walker in walkers) walker.Sample(cue, cue, false);
            start?.Invoke();
            foreach (var walker in walkers) walker.Begin();
            started = true;
        }
        foreach (var walker in walkers) walker.Sample(time, cue, started);
    }

    private sealed class Walker
    {
        private readonly RichAI agent;
        private readonly AIDestinationSetter setter;
        private readonly Animator animator;
        private readonly Vector3 origin;
        private readonly Quaternion rotation;
        private float elapsed;

        private readonly Transform destination, look;
        private readonly GameObject blood;
        private readonly bool dormant, attack;
        private readonly float radius;
        private bool arrived;
        private bool humanoid, hasSpeed;

        internal Walker(GameObject actor, Transform destination = null, Transform look = null,
            float speed = 0, float radius = 0, GameObject blood = null)
        {
            this.destination = destination;
            this.look = look;
            this.blood = blood;
            this.radius = radius;
            dormant = !actor.activeSelf;
            attack = blood || actor.GetComponent<SpiderEndingBehaviour>();
            agent = actor.GetComponent<RichAI>();
            if (speed > 0) agent.maxSpeed = speed;
            setter = actor.GetComponent<AIDestinationSetter>();
            animator = actor.GetComponent<Animator>();
            origin = actor.transform.position;
            rotation = actor.transform.rotation;
            actor.GetComponent<Seeker>().enabled = true;
            agent.canMove = agent.canSearch = false;
            agent.updatePosition = agent.updateRotation = false;
            agent.enabled = true;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.speed = 0;
        }

        internal void Reset()
        {
            elapsed = 0;
            if (setter) setter.target = null;
            arrived = false;
            if (blood) blood.SetActive(false);
            if (dormant) agent.gameObject.SetActive(false);
            agent.destination = Vector3.positiveInfinity;
            agent.Teleport(origin, true);
            agent.simulatedRotation = rotation;
            agent.transform.SetPositionAndRotation(origin, rotation);
            if (dormant) return;
            animator.Rebind();
            animator.Update(0);
            animator.speed = 0;
        }

        internal void Begin()
        {
            agent.canMove = agent.canSearch = false;
            if (dormant) agent.gameObject.SetActive(true);
            agent.isStopped = false;
            agent.gravity = Vector3.zero;
            agent.simulatedPosition = origin;
            agent.simulatedRotation = rotation;
            agent.destination = (destination ? destination : setter.target).position;
            if (destination)
            {
                humanoid = animator.parameters.Any(p => p.name == "ForwardMovement");
                hasSpeed = animator.parameters.Any(p => p.name == "Speed");
            }
            agent.SearchPath();
        }

        internal void Sample(float time, float cue, bool started)
        {
            if (!started && dormant) { elapsed = time; return; }
            float until = started && agent.pathPending ? cue : time;
            animator.speed = 1;
            try
            {
                while (elapsed < until)
                {
                    float next = Math.Min(until, elapsed + 1f / 30);
                    if (elapsed < cue) next = Math.Min(next, cue);
                    float dt = next - elapsed;
                    if (started && elapsed >= cue && agent.hasPath)
                    {
                        if (destination && !arrived &&
                            (agent.reachedEndOfPath || Vector3.ProjectOnPlane(agent.position - agent.destination, Vector3.up).magnitude <= radius))
                        {
                            arrived = true;
                            if (blood) blood.SetActive(true);
                            if (attack) animator.SetInteger("AbilityIndex", 201);
                        }
                        if (hasSpeed) animator.SetFloat("Speed", arrived ? 0 : 1);
                        if (humanoid)
                        {
                            animator.SetBool("Moving", !arrived);
                            animator.SetFloat("ForwardMovement", arrived ? 0 : 1);
                        }
                        if (arrived)
                        {
                            if (look)
                            {
                                var dir = Vector3.ProjectOnPlane(look.position - agent.position, Vector3.up);
                                if (dir.sqrMagnitude > .0001f)
                                    agent.transform.rotation = Quaternion.RotateTowards(agent.transform.rotation,
                                        Quaternion.LookRotation(dir), dt * agent.rotationSpeed);
                            }
                        }
                        else
                        {
                            agent.MovementUpdate(dt, out var position, out var facing);
                            agent.FinalizeMovement(position, facing);
                            agent.transform.SetPositionAndRotation(agent.position, agent.rotation);
                        }
                    }
                    animator.Update(dt);
                    elapsed = next;
                }
            }
            finally { animator.speed = 0; }
        }
    }
}
