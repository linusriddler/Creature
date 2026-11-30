using UnityEditor.Experimental.GraphView;
using UnityEngine;

public class MiniFireball : MonoBehaviour
{
    public Camera topDownCamera;
    public float acceleration = 10f;
    private Rigidbody rb;
    public GameObject miniFireball;
    void Start()
    {
        rb = GetComponent<Rigidbody>();
    }
    void FixedUpdate()
    {
        Ray ray = topDownCamera.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        if (groundPlane.Raycast(ray, out float distance))
        {
            Vector3 targetPosition = ray.GetPoint(distance);
            Vector3 direction = targetPosition - transform.position;
            direction.y = 0f;
            direction.Normalize();
            rb.AddForce(direction * acceleration, ForceMode.Acceleration);
        }
    }
    void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Target"))
        {
            Destroy(miniFireball);
            //Change Battle Stats Here
        }
    }
}
