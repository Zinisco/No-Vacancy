using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu]
public class DialogueSequence : ScriptableObject
{
    public List<DialogueLine> lines;

    public bool HasPlayableLines => lines != null && lines.Exists(line => line != null &&
        (!string.IsNullOrWhiteSpace(line.text) || line.voiceClip != null));
}