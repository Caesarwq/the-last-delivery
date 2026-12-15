# THE LAST DELIVERY

> *Wednesday. Thursday. Friday. Same driver every night.*

**The Last Delivery** is a first-person psychological horror game with a low-fi, PS2-era look, made in Unity.

It is October 2017 in a quiet American suburb. Fifteen-year-old **Ethan Miller** is home alone for a few nights. He orders dinner through a delivery app, and every night the same driver brings it: **Daniel**. On the first night he only drops off the food. On the second night he says something that doesn't sit right. On the third night, a rainy Friday, Ethan realizes Daniel never really left.

> 🚧 **Work in progress.** Nights 1 and 2 can be played from start to finish. Night 3 currently stops after its first chapter.

---

## Features

- **PS2-style rendering**: a low-resolution render target, point-filtered 256 px textures and a custom `PS2Screen` shader. The UI is also drawn at the low resolution.
- **A 2017 smartphone** (`Tab`) that fills the screen:
  - home screen with app icons;
  - iMessage-style chats with a typing indicator;
  - you can't send another message until the other person replies;
  - contacts and phone calls;
  - notification banners.
- **MunchRun**, a fictional food delivery app: browse the menu, check out, and follow the order live with a progress bar and the driver's card.
- **Night structure**: Wednesday, Thursday and Friday, each with a title card, a date, a clock and a to-do list. Chores include homework, dishes, trash, laundry and TV.
- **Daniel**: an NPC who drives up to the house, walks to the porch, rings the bell, talks through subtitles and hands over the bag. If you don't open the door, he leaves it on the porch. What he does after leaving changes from night to night.
- **The Miller house**: a fully walkable two-story home with a garage, a porch, a back yard and the street out front.
  - Door peephole and doorbell.
  - Flashlight.
  - Climb from the bathroom window onto the garage roof.
- **Procedural audio**: rain, doorbell, car engine and phone sounds are generated in code.
- **One-click scene setup** from an editor menu.

## Controls

| Key | Action |
|---|---|
| `W A S D` | Move |
| Mouse | Look |
| `Shift` | Run |
| `Ctrl` / `C` | Crouch |
| `E` | Interact (doors, chores, peephole, items) |
| `F` | Flashlight |
| `Tab` | Phone |
| `W` / `S`, `A` / `D` (phone) | Navigate; choose a quick reply |
| `E` / `Enter` (phone) | Select / send |
| `Q` / `Backspace` (phone) | Back |
| `Esc` | Release the mouse |

## Getting started

**Requirements:** Unity **6000.7.0f1** (Unity 6) with URP.

1. Clone the repository:
   ```bash
   git clone https://github.com/Caesarwq/the-last-delivery.git
   ```
2. Open the folder in Unity Hub with **Add project from disk**.
3. Wait for the first import to finish.
4. From the top menu, choose **The Last Delivery → Evi ve Mahalleyi Kur**. This builds and saves `Assets/TheLastDelivery/Scenes/MillerHouse.unity`.
5. Press **Play**.

To start on a particular night while testing, select the `NightDirector` object and change **Start Night**: 0 is Wednesday, 1 is Thursday and 2 is Friday.

## Project layout

```
Assets/TheLastDelivery/
├── Art/            Textures and prop models (FBX), with their import settings
├── Characters/     Daniel (rigged humanoid, facial expression textures)
├── Editor/         Scene builder, texture and model import rules
├── Scenes/         MillerHouse.unity (generated)
├── Scripts/
│   ├── Audio/        Procedural sounds
│   ├── Core/         Input wrapper, global game state
│   ├── Interaction/  Doors, doorbell, peephole, pickups, climbing
│   ├── NPC/          Daniel, his car, procedural posing
│   ├── Phone/        Phone system, UI, messages, MunchRun
│   ├── Player/       First-person controller, flashlight
│   ├── Rendering/    PS2 display
│   └── Story/        Nights, chores, deliveries, HUD and subtitles
└── Shaders/        PS2Screen shader
```

## Roadmap

- [x] First-person controller, doors, flashlight, PS2 display
- [x] Two-story house, garage, yard and street
- [x] Phone, messages, calls and the MunchRun app
- [x] Daniel's model and deliveries; nights 1 and 2
- [ ] Night 3, chapters 2 to 7
- [ ] Basement and fuse box
- [ ] Daniel inside the house: stalking AI, hiding, chase
- [ ] Sound design and music
- [ ] Menus, saving and settings
- [ ] Endings

## Note

All characters, places and brands in this game, including MunchRun, are fictional.
