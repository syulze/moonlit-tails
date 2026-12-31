# Day 0 — Bartender training

Start from `MainMenu`. **Tutorial** opens Day 0 directly. **Play** opens three icons:

- **Continue** resumes an unfinished first tutorial or the last saved story checkpoint. It is dimmed when there is no save.
- **New Game** starts with training on the first playthrough. Once training is complete it starts Day 1. Replacing an existing save requires confirmation.
- **Back** returns to the main menu.

The story saves locally after a whole customer group has been served, at the end of the day, after shop purchases and at the start of the next day. Continue restores the day, coins, customer progress, choices, pending gifts and tip jar. An unfinished group starts again with clean glasses. Opening `MoonlitBar_VR` directly in the editor starts the story without changing the saved game.

The `BartenderTraining` scene loads the bar additively. It runs its own customer schedule, shop and scoring. The game loads a fresh copy of the bar for Day 1, so practice coins, gifts, props and orders stay in training.

## What to do

Follow the gold outlines and blue **HERE** markers. Pinch or grip to grab, including at a distance. Poke buttons with a fingertip. **Hint** and **Reset** are together on the counter. Reset brings props back and keeps guided progress. In the solo challenge it also empties the drinks for another attempt.

1. **Cola Lantern:** Wave, look at the ticket and the catalogue, then poke **Order**. Shake Whiskey and Cola in the capped shaker. Uncap, pour into Rocks, add ice and a cherry, place on the middle coaster and ring.
2. **Bourbon Bloom:** Stir Bourbon and Tonic Water in the Stir Cup. Pour twice into the Highball to empty the cup. Shake Bourbon and Orange Peel in the Stir Cup and pour once on top. Add ice and lemon. This guest requests one extra Sweet point: press **+ Sweet** on the panel before ringing.
3. **Sweet Thunder:** Look it up with **Order** and make it independently. All three orders require zero penalties.
4. **Gift:** Buy the practice gift, return to the bar, collect it from the shelf below the catalogue and give it to the guest using the middle coaster and bell. Press **Start Day 1**. If a story save already exists, the final button returns to the main menu to preserve that save.

The next required step is saved in `Moonlit.Training.Step.v1` in PlayerPrefs. Returning rebuilds the ingredients and drink for the current guided step. Partial actions within a step and an unfinished solo drink are retried. Pressing **Start Day 1** clears that checkpoint and sets `Moonlit.Training.Completed`. Replaying the tutorial leaves completion intact.

## Checks

Run Unity with `-batchmode -nographics -projectPath Unity -executeMethod MoonlitTails.EditorTools.TrainingPlayTest.RunBatch`. The test uses separate preferences and drives scene changes, grabs and gameplay methods without a headset. It checks the Play menu, camera alignment, rejection of mistakes, serving, store and gift progression, story isolation and checkpoint recovery.

On a headset, check the positions of the instructions and Hint button, gaze targets, far grabs, cap, stirring and shaking, and the reach of the catalogue and store buttons with both controllers and hand tracking.
