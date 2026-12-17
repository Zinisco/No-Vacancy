using System;
using UnityEngine;

[Serializable]
public class DialogueLine
{

    public string speaker;
    [TextArea(5, 5)]
    public string text;

    public AudioClip voiceClip;
}