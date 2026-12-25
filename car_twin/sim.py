"""Time integration: fixed-step 4th-order Runge-Kutta."""
import numpy as np

from .vehicle import derivatives


def simulate(p, driver, state0, t_end, dt=1e-3, stop=None):
    """Run the model.

    driver(t, state) -> (steer_rad, throttle 0..1, brake 0..1)
    stop(t, state)   -> True to end early (optional)
    Returns a dict of numpy arrays: t, the six states and every signal from `info`.
    """
    state = np.asarray(state0, dtype=float)
    n = int(round(t_end / dt))
    names = ["X", "Y", "psi", "vx", "vy", "r"]
    log = {k: [] for k in ["t", "steer", "throttle", "brake"] + names}
    t = 0.0
    for _ in range(n + 1):
        u = driver(t, state)
        k1, info = derivatives(state, u, p)
        for i, k in enumerate(names):
            log[k].append(state[i])
        log["t"].append(t)
        log["steer"].append(u[0]); log["throttle"].append(u[1]); log["brake"].append(u[2])
        for k, v in info.items():
            log.setdefault(k, []).append(v)
        if stop is not None and stop(t, state):
            break
        k2, _ = derivatives(state + 0.5 * dt * k1, u, p)
        k3, _ = derivatives(state + 0.5 * dt * k2, u, p)
        k4, _ = derivatives(state + dt * k3, u, p)
        state = state + dt / 6.0 * (k1 + 2 * k2 + 2 * k3 + k4)
        t += dt
    return {k: np.array(v) for k, v in log.items()}
