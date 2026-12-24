using UnityEngine;

namespace DeformationSnow
{
    /// How the ball moves. Speeds are in metres per second.
    [CreateAssetMenu(fileName = "PlayerData", menuName = "PlayerData", order = 0)]
    public class PlayerData : ScriptableObject
    {
        [Header("Rolling")]
        public float rollSpeed = 12.5f;
        public float sprintSpeed = 18.5f;
        [Tooltip("While laying snow.")]
        public float buildSpeed = 6f;
        [Tooltip("While digging.")]
        public float digSpeed = 7.5f;
        public float acceleration = 55f;
        [Tooltip("Used when turning and reversing.")]
        public float turnAcceleration = 110f;
        public float braking = 26f;

        [Header("In the air")]
        public float airAcceleration = 32f;
        [Tooltip("While rising with the jump button held.")]
        public float riseGravity = 30f;
        public float fallGravity = 46f;
        public float jumpHeight = 4.5f;
        [Tooltip("When jumping right out of a slam.")]
        public float slamJumpHeight = 9f;
        [Tooltip("A jump pressed this long before landing still counts.")]
        public float jumpBuffer = .14f;
        [Tooltip("A jump pressed this long after rolling off an edge still counts.")]
        public float coyoteTime = .14f;
        public float slamSpeed = 38f;

        [Header("Hitting trees and signs")]
        public float hitStunTime = .22f;
        public float hitBounce = .55f;

        [Header("Size")]
        [Tooltip("Diameter of a full ball before anyone has taught the player to go bigger.")]
        public float maxScale = 2.2f;
    }
}
