Concept 04 • Editable world

Open Assets/Scenes/World_Development.unity. Choose Kozhikode > Concept 04 > Show editable roads. The Scene view shortcuts in that menu focus on each district. Play Mode is not required to view the roads. The 47 scenes in Assets/Concept04/Editable replace the corresponding original sections in Build Settings. They keep the same names for streaming. Avoid opening both copies of a section together. Save any intentional edits to the editable copies. Roads and lane markings are baked meshes. They are not spline objects. Some building and tree meshes are grouped per section.

The original 47 scenes and terrain data remain in place. The old runtime overlay is bypassed when the edited set is enabled. The home, player, some landmarks and gameplay objects still spawn in Play Mode. Never regenerate terrain over a newer edited scene.

For rollback with the editor closed, move the new Editable and Editor folders and their .meta files out of Assets/Concept04, then restore ProjectSettings/EditorBuildSettings.asset and Assets/Concept04/EasternRoads.cs and Readme.txt from the pre-editor backup. Preserve any later edits first.

Map data © OpenStreetMap contributors. ODbL 1.0. https://www.openstreetmap.org/copyright
