using UnityEngine;

public class FollowCam : MonoBehaviour
{
    public Transform targetTr;
    public Transform eyeTr;
    public Transform aimingEyeTr;

    [Range(2.0f, 20.0f)]
    public float distance = 10.0f;

    [Range(0.0f, 10.0f)]
    public float height = 2.0f;

    public float firstPersonDistance = 0.5f;
    public float damping = 10.0f;
    public float targetOffset = 2.0f;

    private Vector3 velocity;
    private bool isFirstPerson;

    private void LateUpdate()
    {
        GameManager manager = GameManager.instance;
        bool isGameOver = manager != null && manager.IsGameOver;
        bool isReloading = manager != null && manager.IsReloading;
        if (!isGameOver && Input.GetKeyDown(KeyCode.V))
            isFirstPerson = !isFirstPerson;

        Transform eye = isFirstPerson ? eyeTr : null;
        if (eye == null && !isGameOver && !isReloading && Input.GetKey(KeyCode.Tab))
            eye = aimingEyeTr;

        if (eye != null)
        {
            velocity = Vector3.zero;
            transform.SetPositionAndRotation(eye.position, eye.rotation);
            return;
        }

        if (targetTr == null)
        {
            velocity = Vector3.zero;
            return;
        }

        Vector3 position = targetTr.position - targetTr.forward * distance + Vector3.up * height;
        if (Time.deltaTime > 0f)
            transform.position = Vector3.SmoothDamp(transform.position, position, ref velocity, damping);

        Vector3 lookTarget = targetTr.position + targetTr.up * targetOffset;
        if ((lookTarget - transform.position).sqrMagnitude > 0.0001f)
            transform.LookAt(lookTarget);
    }
}
