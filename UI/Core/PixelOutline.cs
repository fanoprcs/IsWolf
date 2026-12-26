using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>像素文字描邊：以 1 介面像素向八個方向複製字形，邊緣永遠是銳利的實心像素。</summary>
[DisallowMultipleComponent]
public class PixelOutline : BaseMeshEffect
{
    public Color OutlineColor = Color.black;

    private static readonly Vector2[] Offsets =
    {
        new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1),
        new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1)
    };

    private static readonly List<UIVertex> Source = new List<UIVertex>();
    private static readonly List<UIVertex> Output = new List<UIVertex>();

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        Source.Clear();
        Output.Clear();
        vh.GetUIVertexStream(Source);
        for (int d = 0; d < Offsets.Length; d++)
        {
            for (int i = 0; i < Source.Count; i++)
            {
                UIVertex v = Source[i];
                v.position += (Vector3)Offsets[d];
                Color32 c = OutlineColor;
                c.a = (byte)(c.a * v.color.a / 255);
                v.color = c;
                Output.Add(v);
            }
        }
        Output.AddRange(Source);
        vh.Clear();
        vh.AddUIVertexTriangleStream(Output);
    }
}
