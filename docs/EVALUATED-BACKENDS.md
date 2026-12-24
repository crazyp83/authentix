# Evaluated backends

Candidates checked and not added to the Phase 1 backend list. See [ARCHITECTURE.md](ARCHITECTURE.md).

## DOS95

**Decision:** not a fit as a core Authentix backend right now.

Checked on 2026-12-24 against [getdos95.com](https://getdos95.com),
[RELEASE-NOTES.txt](https://getdos95.com/RELEASE-NOTES.txt) (DOS95 1.0 Beta 2), and
[the project announcement](https://x.com/JoelLagace1/status/2135839270715961551) (23–24 December 2026).

### Why not

1. **Licensing and redistribution.** Setup installs MS-DOS 7.1 and the beta bundles Windows 3.1, both
   proprietary Microsoft operating systems. That conflicts with Authentix's rule against bundling or
   auto-downloading copyrighted OS or ROM images. DOS95 Update lists an optional beta FreeDOS core, and
   classic Mac support uses Executor with no Apple ROM.
2. **No GitHub releases or public source repository.** Authentix installs managed backends from official
   GitHub releases. DOS95 ships ISO and disk images from getdos95.com, with SHA-256 checksums. Modified
   source for its open-source components (Wine, Mesa, Executor, Nuked OPL3, Munt, FluidSynth, and others)
   is listed only as available on request.
3. **Wrong shape, and an early beta.** DOS95 is a full custom 32-bit operating system for bare metal or a
   QEMU virtual machine (via its QEMU Launcher), not a per-game launcher. Beta 2 shipped with a hotfix
   after Beta 1 live-update regressions. The release notes state that it is AI-built, with known gaps:
   no multi-monitor, no USB printing, and no Unicode in native apps.

### Ideas for Phase 2

1. **Audio and 3D presets.** Configure Nuked OPL3, FluidSynth, Munt (MT-32, user-supplied ROMs only), and
   OpenGLide / Glide defaults per profile.
2. **Boot and runtime smoke tests.** DOS95 boots the real OS in QEMU before a release ships. The same
   pattern would suit later 86Box and DOSBox-X regression tests.
3. **Classic Mac, after Phase 2.** Executor 2000 Pro is a ROM-less re-implementation of the classic Mac
   Toolbox, if Authentix ever expands beyond MS-DOS and Windows 98.
