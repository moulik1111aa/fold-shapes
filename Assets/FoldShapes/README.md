# Fold Shapes

A puzzle game made only of simple shapes. A black ball walks on blocks in 3D. Press FOLD and the whole world flattens into the 2D picture you see from the camera's side; walk there, then UNFOLD back into 3D somewhere new. No story, no characters: 26 puzzles in 4 chapters.

- **FOLD:** blocks at any depth line up when flat; turn the camera and each side folds differently.
- **COLOURS:** pink blocks exist only when flat; blue and red only in 3D, unless you fold through a matching coloured window.
- **CUBES:** push yellow cubes; a picture lock opens only when the flat view matches a picture.
- **TWINS:** a ball and a cube move together and must each reach their own target.

## Play it in Unity (Windows, Unity 6.7)

1. Unzip `FoldShapes_part1_of_2.zip`. You get a folder called `FoldShapes`.
2. Open your Unity 6.7 project (the URP Empty Template is fine).
3. Drag the `FoldShapes` folder into the **Assets** panel of the Project window.
4. Wait for Unity to finish compiling (the spinner at the bottom right stops).
5. In the top menu choose **Shapes > Play**. It makes its own scene and starts the game.

Other menu items: **Shapes > Open Scene**, **Shapes > Reset Progress**, **Shapes > Build Android APK**.

It works with either input setting (Edit > Project Settings > Player > Other Settings > Active Input Handling).

### Controls

On a phone, swiping is the main control. The buttons are small and pale so they stay out of the way.

| | Keyboard | Touch |
|---|---|---|
| Move | Arrow keys or WASD | Swipe anywhere. Keep your finger down and keep dragging to take several steps |
| Fold / unfold | F or Space | Double tap anywhere, or the round FOLD button, bottom right |
| Turn camera | Q and E | TURN buttons beside FOLD, or tap a side square (L, B, R) in the compass at the top right |
| Arrow buttons on or off | P | The PAD switch at the top. Off hides only the arrow pad; FOLD and TURN stay |
| Undo / restart | Z (or Backspace), R | UNDO, RESET |
| Menu | Esc or M | MENU |
| Next level after a win | Enter or Space | Tap anywhere |

Flat, you can only go left and right. You can't turn the camera while flat. The FOLD button goes pale when a fold would fail from this side; press it anyway to see why.

The game works upright (portrait) as well as sideways. Upright, the puzzle takes the middle of the screen and the buttons sit along the bottom.

### If something looks wrong

- **Colours look tinted:** you added the game to a scene with post-processing. Use **Shapes > Play**, which makes a clean scene.
- **The shapes don't draw (empty paper):** open your URP renderer asset (Project window > Assets > Settings > the "Renderer" asset), and set **Depth Priming Mode** to **Disabled**.

## Make the Android APK on your own PC (no GitHub needed)

1. Open **Unity Hub > Installs**.
2. Click the gear next to **Unity 6.7 (6000.7.0f1)** > **Add modules**.
3. Tick **Android Build Support**, with **OpenJDK** and **Android SDK & NDK Tools** under it, then **Install**.
4. Back in Unity: **File > Build Profiles**, pick **Android**, click **Switch Platform** and wait.
5. Choose **Shapes > Build Android APK**, then **Build**. The first build takes a while.
6. The file is `Builds/Android/FoldShapes.apk` inside your project folder (Unity opens the folder when done).
7. Copy it to your phone and open it. Android asks once to allow installs from this source.

## Make the APK on GitHub (the `repo` folder)

The `repo` folder in `FoldShapes_part2_of_2.zip` is a small Unity project with a GitHub Actions workflow (`.github/workflows/android.yml`). It builds the APK with GameCI and attaches it to a GitHub Release.

### The secrets it needs

On GitHub: your repository > **Settings > Secrets and variables > Actions > New repository secret**. Add:

- **UNITY_LICENSE:** the whole text of your licence file. On Windows, sign in to Unity Hub, then open `C:\ProgramData\Unity\Unity_lic.ulf` in Notepad and copy everything.
- **UNITY_EMAIL:** the email of your Unity account.
- **UNITY_PASSWORD:** your Unity account password.

**About the password.** GameCI's current instructions for a free (Personal) licence ask for all three secrets. Unity stopped offering manual licence activation for Personal licences, and I couldn't test whether the licence file alone is accepted. So I can't promise it works without a password. If you signed up with an email link or Google and have no password, you can set one without changing how you sign in: go to id.unity.com, click **Forgot your password?**, enter your email and follow the mail. If you'd rather not, the local build above needs no password at all.

### Running it

1. Copy the contents of the `repo` folder into your GitHub repository and push.
2. On GitHub: **Actions > Build Android APK > Run workflow**.
3. When it finishes (green tick), open **Releases** on the repository page; the APK is attached there.

The APK is signed with Unity's debug key: fine to install and share for testing, but the Play Store needs your own key.

## What is in the folders

- `unity/FoldShapes/`: the game (scripts, shaders, levels, font). The same folder is in `repo/Assets/FoldShapes/`.
- `unity/FoldShapes/Resources/FoldShapes/Levels.txt`: all levels as plain text (format at the top of the file).
- `tools/`: a Python copy of the rules with a solver (`analyze.py` proves every level solvable), the level generator and the picture renderer.
- `previews/`: a 3D picture and a flat picture of every level.

The font is Inter Display Bold (SIL Open Font License, see `FoldFont-LICENSE.txt`), used because a condensed face wasn't available; the titles are squeezed sideways to look condensed.
