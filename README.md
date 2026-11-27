# Fish AI & Physics Simulation (Unity / C#)

**Status:** Active Development (Technical Prototype)

A modular, physics-driven fish AI and procedural animation system built in **Unity 3D (C#)**. Designed for realistic freshwater fishing simulation, combining Boids-based schooling, terrain-aware obstacle avoidance, autonomous bottom-foraging, procedural spine animation, and dynamic hooked-struggle mechanics.

## Core Modules

* **`CarpSchoolManager.cs`** — Manages fish spawning with surface-to-riverbed raycasting and spatial neighbor queries for schooling behavior.
* **`CarpController.cs`** — Physics-based locomotion integrating Boids flocking (separation, alignment, cohesion), Perlin-noise wandering, whisker raycast obstacle avoidance, hydrodynamic lateral damping, and shallow-water depth awareness.
* **`ProceduralSwimming.cs`** — Real-time bone-chain spine animation scaling tail-beat frequency to Rigidbody velocity, turn-induced body curvature, and smooth blending into out-of-water flopping physics.
* **`CarpFeedingBehavior.cs`** — Autonomous state machine (Idle, Diving, Foraging, Recovering) simulating bottom-feeding dive angles, ground-clearance control, and natural swaying motion.
* **`CarpBaitHunter.cs`** — Proximity bait detection, targeted strike interception, and dynamic `SpringJoint` hook attachment to the fishing line.
* **`FishStruggleBehavior.cs`** — Multi-phase fight AI (Initial Shock Run, Burst Run, ZigZag, Exhausted, Idle) with weight/scale drag calculations, stamina management, shallow-water escape probing, surface-break head control, and out-of-water pendulum physics.

## Demo

*(Gameplay demo GIFs coming soon — showcasing procedural schooling AI and hooked struggle mechanics)*
