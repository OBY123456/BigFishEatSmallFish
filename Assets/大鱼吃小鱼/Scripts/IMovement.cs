using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface IMovement
{
    void Tick(Rigidbody rb, float currentSpeed);
    bool IsActive { get; set; }
}
