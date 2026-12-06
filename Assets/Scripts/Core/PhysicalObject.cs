using System.Collections.Generic;
using UnityEngine;

public abstract class PhysicalObject : MonoBehaviour
{
    private static readonly List<PhysicalObject> active = new List<PhysicalObject>();
    public static IReadOnlyList<PhysicalObject> Active => active;

    protected virtual void OnEnable()
    {
        if (!active.Contains(this))
            active.Add(this);
    }

    protected virtual void OnDisable()
    {
        active.Remove(this);
    }

    public virtual void ResetState() { }
}
