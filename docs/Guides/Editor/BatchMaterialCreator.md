# Batch Material Creator

1. Select the source textures in the Project window.
2. Choose **Quiet Static > Utilities > Materials > Bulk Material Creator**.
3. Set **Shader** and **Property Name**. Use a texture property defined by your
   shader, such as `_BaseMap` for a URP Lit material. Set a suffix if needed.
4. Run the wizard. Each generated `.mat` is placed next to its source texture.

Choose a suffix that avoids existing material filenames. The wizard creates
files outside the scene Undo history. [Original script](https://gist.github.com/mikelovesrobots/e526809506a17b4db65b)
