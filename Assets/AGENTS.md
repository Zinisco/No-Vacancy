# No Vacancy — Project Overview and Development Context

## 1. Game Overview

**No Vacancy** is a hotel-themed puzzle game being developed in Unity using C#. It is inspired by *Is This Seat Taken?*, where players must arrange characters in specific locations based on their individual preferences and relationships.

The player takes on the role of a hotel manager responsible for assigning guests to hotel rooms while satisfying as many guest preferences as possible.

No Vacancy is a cozy, relaxed and untimed hotel restoration game. Welcome guests, solve accommodation puzzles, earn stars, unlock visible hotel improvements and discover new puzzle scenarios.

The game should be:
- Relaxing but mentally engaging.
- Easy to learn but increasingly challenging.
- Visually readable and intuitive.
- Procedurally generated, with structured difficulty progression.
- Focused on satisfying logical puzzles rather than hotel management simulation.

### Approved future direction

Players will name their hotel. Automatic, predetermined decorative improvements unlock at cumulative best-star milestones. Stars are never spent or consumed. Essential story and gameplay progression remains independent of star thresholds. Keep the ten-chapter, 60-level plan.

Introduce shared rooms and group bookings early. Existing reservations will supply fixed occupants in selected puzzles. Give levels distinct puzzle identities and introduce meaningful decisions instead of relying on more guests or icons. Exclude limited housekeeping, limited services, financial management and extensive decorating customization. These are future plans.

## 2. Core Gameplay Loop

1. A hotel layout is procedurally generated.
2. Guests arrive as cards containing their preferences, requirements, and behaviors.
3. The player examines available rooms and guest preferences.
4. The player assigns guests to rooms by clicking or dragging and dropping cards.
5. Guests visually communicate whether they are satisfied with their current room assignment.
6. The player can rearrange guests freely before submitting.
7. Once every guest has been assigned, the player submits their arrangement.
8. The player receives a hotel star rating based on the percentage of satisfied guests.
9. Every submission saves completion and the highest rating for the active puzzle. Only explicit Continue advances. Nonperfect results offer Keep Arranging to retain every assignment and resubmit. Retry resets the same puzzle. Repeated submissions never add duplicate stars, advance twice or consume an ending.

A perfect arrangement awards five stars.

There is no need to introduce financial management, hotel construction, resource management, or other simulation mechanics at this stage. The primary gameplay is solving guest placement puzzles.

## 3. Hotel Layout

The hotel is represented by a grid of rooms organized into floors and columns.

Each room has:
- A room number.
- A floor index.
- A column index.
- An availability status.
- A collection of room traits representing amenities.

The hotel layout can also contain elevators, closed rooms, and broken elevators.

Closed rooms and elevators cannot accommodate guests.

Working elevators can provide the `NearElevator` room trait to adjacent rooms. Broken elevators do not provide this benefit.

The number of floors, rooms, elevators, available amenities, and closed rooms can be configured through the procedural generation settings.

## 4. Guest Preferences and Behaviors

Guests are represented by cards. Each guest can have multiple categories of preferences and characteristics.

### Room Traits

Guests can prefer rooms containing specific amenities.

Room traits are represented by the `RoomTrait` enum. Refer to the existing enum for the complete list of implemented amenities.

### Floor Preferences

Guests can prefer specific floors or floor-related conditions.

These are represented by `FloorPreference`.

### Guest Requirements

Guest requirements represent additional conditions that must be satisfied.

Current requirements include:

- `WantsCleanRoom`
- `HatesElevatorNoise`

### Guest Behavior Traits

Behaviors describe characteristics of guests that can negatively affect other nearby guests.

Current behaviors:

| Enum | Display Name |
|---|---|
| Parties | Loves to Party |
| Smokes | Smoker |
| HasPets | Has Pets |

Behaviors are not preferences that the guest needs satisfied. Instead, they influence the satisfaction of other guests.

`Snores` was intentionally removed from the design because it was not considered realistic or mechanically interesting enough to affect neighboring hotel rooms. Do not reintroduce it.

### Guest Adjacency Preferences

Adjacency preferences determine which other guests someone wants or does not want nearby.

Current preferences:

| Enum | Display Name |
|---|---|
| HatesSmokingNeighbor | Hates Smoking |
| HatesLoudNeighbor | Hates Loud Noises |
| WantsNamedGuestNeighbor | Wants to be near [Guest Name] |
| AllergicToPets | Allergic to Pets |

Named guest preferences store the target guest's name.

## 5. Guest Interaction Rules

The following interaction rules represent the intended game design:

| Behavior | Hates Loud Noises | Hates Smoking | Allergic to Pets |
|---|---|---|---|
| Parties | Conflict | No conflict | No conflict |
| Smokes | No conflict | Conflict | No conflict |
| HasPets | Conflict | No conflict | Conflict |

Pets intentionally interact with multiple adjacency preferences to create more interesting puzzles without introducing unnecessary mechanics.

### Standard Adjacency

Standard adjacency means immediately neighboring rooms on the same floor.

This applies to:
- Smoking conflicts.
- Pet allergy conflicts.
- Named guest neighbor preferences.

### Noise Adjacency

Noise travels both horizontally and vertically.

A room is noise-adjacent when it is:
- Immediately to the left or right on the same floor.
- Directly above or below on an adjacent floor.

Diagonal rooms are not considered noise-adjacent.

Both partying guests and guests with pets should disturb nearby guests who hate loud noises.

### Conflicting Guest Characteristics

The generator should not create guests whose own behaviors contradict their preferences.

Examples of invalid combinations:
- Parties and Hates Loud Noises.
- Smokes and Hates Smoking.
- Has Pets and Allergic to Pets.
- Has Pets and Hates Loud Noises.

These combinations should be prevented during generation, without accidentally removing required interactions from the puzzle.

## 6. Procedural Level Generation

No Vacancy uses procedural generation rather than manually designing every puzzle.

The generation system must create puzzles that are both solvable and interesting.

The general generation pipeline is:

1. Generate the hotel layout.
2. Generate room traits and amenities.
3. Configure elevators and closed rooms.
4. Generate guests using available rooms as the basis for their preferences.
5. Assign guest behaviors and additional requirements.
6. Assign adjacency preferences and required guest interactions.
7. Validate the generated puzzle.
8. Reject invalid or uninteresting puzzles and generate another candidate.
9. Convert the accepted puzzle into a runtime `LevelConfig`.
10. Load the puzzle into the gameplay scene.

The generator uses seeds so that puzzles can be reproduced. Retrying a level should preserve the original puzzle rather than generate a different one.

### Generation compatibility

Campaign record generatorVersion zero (including missing version on saved seeds) preserves the historical stream and rules. Never upgrade a seeded record in place or silently replace a fingerprint mismatch. New puzzles and first-time legacy replacements use version one. Scenic View and Balcony require physical floor 2 or higher. Never combine Near Stairs with Hates Elevator Noise on a new guest. Historical placements and solver evaluation retain their original semantics.

### Solvability

Every accepted puzzle must have at least one complete arrangement in which all guests are satisfied.

Checking whether each guest individually has a compatible room is not sufficient. Multiple guests may compete for the same room, or their adjacency preferences may conflict.

The validator must check complete guest-to-room arrangements.

### Interesting Puzzles

A solvable puzzle is not necessarily an interesting puzzle.

The existing validation approach also attempts to ensure that a meaningful proportion of guests have multiple individually compatible rooms.

The player should need to consider how different guests interact rather than simply match every guest to their only compatible room.

Required guest interactions should also be meaningful. For example, if a puzzle introduces a partying guest and a guest who hates loud noises, their potential room assignments should create an actual placement consideration.

Avoid making puzzles unnecessarily difficult to generate or introducing expensive exhaustive searches without considering performance.

## 7. Required Guest Interactions

Difficulty milestones can specify required guest interactions through `GuestInteractionType`.

The intended interaction types are:

- `PartyNoise`
- `Smoking`
- `Pets`

These allow a chapter or difficulty milestone to guarantee that a particular mechanic appears in the generated puzzle.

For example, requiring `PartyNoise` should produce:
- At least one guest who parties.
- At least one different guest who hates loud noises.

Requiring `Smoking` should produce:
- At least one guest who smokes.
- At least one different guest who hates smoking.

Requiring `Pets` should produce:
- At least one guest with pets.
- At least one different guest who is allergic to pets.

Randomly assigning behaviors and preferences alone is insufficient because the mechanic being introduced may not appear in a generated puzzle.

Required interactions must survive any cleanup or conflict-prevention logic.

## 8. Chapters and Difficulty Progression

The game uses chapters to gradually introduce new mechanics.

Chapters are configured using `ChapterConfig` ScriptableObjects.

The current design uses six puzzles per chapter, with difficulty milestones at levels 1, 3, and 5.

| Milestone | Applies To |
|---|---|
| Level 1 | Levels 1–2 |
| Level 3 | Levels 3–4 |
| Level 5 | Levels 5–6 |

Each difficulty milestone can configure:
- Guest count.
- Minimum preferences per guest.
- Maximum preferences per guest.
- Closed room rules by floor.
- Newly unlocked room traits.
- Newly unlocked guest behaviors.
- Newly unlocked guest requirements.
- Required guest interactions.
- Enabled gameplay mechanics.

Previously unlocked mechanics and traits should generally remain available in later chapters.

However, required guest interactions are specific to the active difficulty milestone and should not automatically accumulate like permanent unlocks.

### Campaign persistence and the Hotel Directory

Plan for ten chapters of six levels (60 total). Only count playable levels in the shared ChapterCatalog. The Hotel Directory presents chapters as symbolic floors and levels as rooms. Unlock the first unfinished level in catalog order regardless of stars. Keep completed levels replayable and retain their highest earned ratings.

LevelProgressManager owns campaign persistence. Assign each chapter a unique immutable campaignId and keep its one-based level numbers stable. Append new content. CampaignRecords in PlayerPrefs is authoritative after migration. The existing flat keys are compatibility mirrors. Preserve TutorialCompletion separately. Legacy completions may have unknown stars and no original seed. Mark the first successful replacement puzzle as such and reuse it.

One seed initializes the entire generation stream. Persist it only after acceptance with the attempt number and a fingerprint of the ordered LevelConfig. A changed generator or configuration can make a puzzle unreproducible. Refuse mismatches without replacing the record. Older saves without fingerprints cannot verify their original content.

Keep the main destination independent of the active campaign, replay or Inspector session. Replay suppresses automatic introductions and tutorials and can improve ratings without moving progression. Inspector sessions stay in memory. At the configured boundary, retain completion so appended levels become available. The MainMenu Hotel Directory builds symbolic floors from the catalog, starting with Chapter 1 at the bottom and rooms increasing left to right. Keep the selection controls outside the vertical scroll area. Use locks, a Next marker and highest known stars, or a check for unknown historical ratings. Selection alone never launches a puzzle. Play confirms the current destination and Replay uses TryReplay. Focus the next chapter on entry and the selected room after replay. Replay results return to the Directory. When all configured levels are complete, disable puzzle Continue and focus the last floor. Require confirmation before replacing an existing campaign. Cancel and Escape preserve it.

### Campaign completion

Keep the individual final result and Retry before the summary. Only normal campaign completion proceeds to the summary. Show completed levels and known best stars against the configured level and star totals. Main Menu and Hotel Directory remain available. Replay and Inspector submissions never trigger the ending or summary.

ChapterCatalog binds its heading and message to the last playable chapter's stable completionChapterId. The current Act I boundary has narrativeEnding disabled. Appending chapters restores sequential Continue and intro eligibility while retaining existing records. A stale boundary uses generic wording and cannot trigger a narrative ending.

For the actual story finale explicitly enable narrativeEnding at the matching boundary. Assign an optional DialogueSequence with a unique stable endingDialogueId. Use the existing story canvas without starting gameplay. Finish or intentional Skip records the ID in TutorialCompletion. Interruption leaves it unseen, so Resume Ending replaces disabled Continue until playback finishes. Resume restarts the sequence without a puzzle. Only a successful New Game clears that history. Missing or empty sequences go directly to the summary.

### Chapter 3

Chapter 3 focuses on introducing guest behaviors and adjacency conflicts while retaining a two-floor hotel layout.

The intended progression is:

| Levels | Required Interactions |
|---|---|
| 1–2 | PartyNoise |
| 3–4 | Smoking |
| 5–6 | PartyNoise and Smoking |

Pets are another supported behavior intended to introduce additional complexity.

The chapter configuration system should remain flexible enough to adjust difficulty and introduce mechanics without rewriting the generator.

## 9. Existing Code Architecture

The project already has an established architecture. Work within it rather than replacing functioning systems unnecessarily.

### Gameplay

**GameManager.cs**

Coordinates the gameplay scene, including:
- Room creation.
- Guest card creation.
- Guest queue and card drawing.
- Card selection.
- Drag-and-drop interactions.
- Moving and swapping guests.
- Guest satisfaction updates.
- Puzzle submission.
- Star ratings.
- Retry and continue actions.

**GuestCard.cs**

Represents an individual guest and stores their:
- Name.
- Room preferences.
- Floor preferences.
- Behaviors.
- Requirements.
- Adjacency preferences.
- Current location.
- Satisfaction state.

Contains gameplay-side guest satisfaction logic.

**RoomSlot.cs**

Represents an individual room or elevator slot.

Stores room information, traits, availability, floor and column positions, and the currently assigned guest.

Contains room adjacency logic.

**HandManager.cs**

Manages guest cards in the player's hand, including card layout, insertion, removal, and reordering.

**HandDropZone.cs**

Handles dropping guest cards into the hand area.

**CardAnimationController.cs**

Handles card movement and gameplay animations.

### Procedural Generation

**LevelGenerator.cs**

Responsible for generating hotel layouts, rooms, room traits, guests, and guest interactions.

**LevelValidator.cs**

Responsible for checking room compatibility, guest adjacency restrictions, complete puzzle solutions, and whether generated puzzles are interesting.

**RuntimeLevelGenerator.cs**

Coordinates runtime generation attempts, validates candidate puzzles, and converts accepted generated data into a `LevelConfig`.

**LevelConfigGenerator.cs**

Supports level generation workflows. Inspect its current implementation before modifying it.

**GeneratedRoomData / GeneratedGuestData**

Intermediate data structures used during procedural generation.

**GeneratedLevelStats.cs**

Stores generated puzzle statistics.

### Configuration and Progression

**LevelConfig.cs**

Contains the room and guest data needed to instantiate a playable puzzle.

**LevelGeneratorSettings**

Stores configurable generation parameters.

**LevelRuleset**

Stores allowed traits, behaviors, requirements, and enabled mechanics.

**ChapterConfig.cs**

Defines chapter settings and difficulty milestones.

**LevelProgressManager.cs**

Manages chapter and level progression, puzzle seeds, runtime generation, retries, level completion, and transitions.

It also combines chapter settings and difficulty milestones into the appropriate generation settings for the current puzzle.

### User Interface

**GameUIController.cs**

Coordinates gameplay UI, tooltips, submission controls, and level completion panels.

**TraitTooltipPanel.cs**

Displays room amenities and guest preferences using icons and readable text.

**TooltipTraitRowUI.cs**

Represents an individual tooltip row.

**DialogueManager.cs**

Manages dialogue sequences and chapter introductions.

The project also uses icon databases and display-name utility classes for different trait categories.

### Player-led discovery and visual hierarchy

Teach controls and the core gameplay loop in the opening tutorial. Teach guest and room inspection by clicking during the opening tutorial. The only other automatic lesson introduces the lower requirements section on first visible cleanliness eligibility in Chapter 1. Keep all remaining supplementary tutorials preview-only. Configure each story line's optional speaker on the asset (Dad for the current phone calls). Hide blank tags and keep story Skip at bottom right. Let players discover later mechanics through observation, experimentation and guest satisfaction feedback without unnecessary interruptions. Use concise tooltip labels that identify mechanics without explaining placement consequences.

- Room headers show amenities and intrinsic characteristics. Aim for about three icons where practical, with no display cap or generation constraint.
- Show facility proximity through the physical hotel layout, including for future facilities. Keep all applicable traits in room tooltips.
- Guest cards show preferences, behaviors, requirements and adjacency preferences.
- Guest expressions communicate satisfaction. Room appearance communicates availability.

## 10. Display Name Utilities

Enums should represent internal game logic, not player-facing text.

Use the appropriate display-name utility when displaying a trait in the UI.

Existing or intended utilities include:

- `RoomTraitUtility`
- `FloorPreferenceUtility`
- `GuestBehaviorTraitUtility`
- `GuestRequirementUtility`
- `GuestAdjacencyPreferenceUtility`

Avoid displaying raw enum values using `.ToString()` when a display-name utility exists.

For example, display `Hates Smoking` instead of `HatesSmokingNeighbor`.

Icon databases should remain responsible for retrieving icons, while utility classes should remain responsible for readable labels.

## 11. Playtesting

The project has a direct Game scene testing workflow.

The intended GameManager Inspector controls include:
- Test Chapter.
- Skip Intro During Testing.
- Enable Level Playtesting.
- Test Level Number.

This allows the developer to jump directly to a particular chapter and difficulty milestone without completing previous puzzles.

For example, Chapter 3, Level 5 should immediately generate a puzzle containing both partying and smoking interactions.

Playtesting should:
- Use the normal procedural generation and difficulty configuration systems.
- Avoid infinite scene reload loops.
- Avoid overriding normal story progression when entering through the main menu.
- Avoid modifying the player's saved campaign progress.
- Allow chapter introduction dialogue to be skipped.

## 12. Development Principles

When working on this project:

- Inspect existing scripts before proposing or implementing changes.
- Preserve working gameplay systems.
- Prefer small, focused changes over unnecessary architectural rewrites.
- Keep gameplay logic and procedural validation consistent.
- Keep the project modular and configurable through Unity's Inspector and ScriptableObjects.
- Avoid hardcoding chapter-specific behavior into general gameplay scripts.
- Avoid introducing unnecessary managers, abstractions, dependencies, or design patterns.
- Prioritize readable, maintainable C#.
- Preserve existing serialized Inspector references when possible.
- Consider the performance implications of procedural generation and solution validation.
- Do not introduce new gameplay mechanics unless requested.
- Do not silently change established game design decisions.

Whenever a guest interaction rule changes, verify that it is consistently applied in:
- Guest satisfaction during gameplay.
- Procedural guest generation.
- Puzzle solution validation.
- Required interaction validation.
- Conflicting characteristic prevention.
- Player-facing UI, when applicable.

## 13. Current Development Priorities

The immediate development focus is:

1. Refining guest behavior and adjacency mechanics.
2. Ensuring procedural puzzles are solvable and interesting.
3. Balancing difficulty milestones within chapters.
4. Preventing contradictory guest characteristics.
5. Making individual difficulty milestones easy to playtest.
6. Improving the clarity and consistency of guest tooltips.
7. Keeping the project small enough to finish and release on Steam.

## 14. Instructions for Codex

Treat this document as project context and intended design, not as a guarantee that every described feature has already been fully implemented.

The actual Unity project files are the source of truth for the current implementation.

Some systems may be partially implemented or may have changed since this overview was written.

Before making changes:
1. Inspect the relevant scripts and their dependencies.
2. Understand how the existing implementation works.
3. Identify any discrepancies between the implementation and the intended design.
4. Make the smallest appropriate change that satisfies the requested task.
5. Check affected call sites and related validation logic.
6. Report which files were changed, why they were changed, and any remaining issues.

Do not attempt to rebuild the entire project based on this document. Use it to understand the game and assist with individual development tasks as requested.

## Unity Pipeline Integration

This project uses Unity Pipeline for direct communication between Codex and the running Unity Editor.

### Environment

- Operating system: Windows
- Project root: D:\Unity\No-Vacancy
- Unity version: 6000.3.10f1
- Unity Pipeline version: 1.0.1
- Unity CLI: C:\Users\atwym\AppData\Local\Unity\bin\unity.exe

Always use the actual Unity project root as the working directory when executing Unity commands.

### Verified Commands

- `unity pipeline editors`
- `unity status --until-ready`
- `unity command editor status`
- `unity command`

### Sandbox Permissions

The Codex sandbox blocks localhost communication with Unity Pipeline, resulting in Windows socket error 10013.

This is a known and verified environment restriction, not a Unity project error.

When executing Unity Pipeline commands, request permission to execute outside the sandbox when necessary. Use narrowly scoped approvals where supported.

Do not reinstall Unity Pipeline, modify firewall settings, disable security protections, or introduce alternative Unity integrations to resolve this known restriction.

### Development Workflow

1. Inspect existing scripts and project architecture.
2. Make the requested changes.
3. Use Unity Pipeline to refresh and verify compilation.
4. Inspect compilation errors and relevant console messages.
5. Run relevant tests when available.
6. Verify gameplay changes through Play Mode when appropriate.
7. Report changes, test results, and any remaining issues.

Preserve existing serialized references, scene hierarchies, prefabs, and ScriptableObject configurations unless changes are required by the task.

Never claim that a feature has been tested unless it was actually verified.

Discover available Unity Pipeline commands before attempting unfamiliar Editor operations.

Do not hardcode Editor process IDs or ports because they may change between sessions.