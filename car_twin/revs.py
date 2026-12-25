"""Load driving logs from Stanford's Revs Vehicle Dynamics Database (.mat files).

Everything is put on one 100 Hz clock, in SI units and this project's axes
(x forward, y left, z up; roll > 0 = right side down). Needs scipy.
"""
import numpy as np

DT = 0.01
_CHANNELS = {  # our name: (group, channel, factor)
    "vx": ("insData", "vxCG", 1.0), "vy": ("insData", "vyCG", 1.0),
    "ax": ("insData", "axCG", 1.0), "ay": ("insData", "ayCG", 1.0),
    "az": ("insData", "azCG", 1.0),                      # 9.81 at rest
    "r": ("insData", "yawRate", np.pi / 180),
    "bank": ("insData", "roadBankAngle", np.pi / 180), "grade": ("insData", "roadGradeAngle", np.pi / 180),
    "steer": ("tireData", "roadWheelAngle", np.pi / 180),
    "phi": ("suspData", "bodyRollAngle", np.pi / 180),   # body against wheels, from suspension travel
    "phi_front": ("suspData", "bodyRollAngleFront", np.pi / 180),
    "phi_rear": ("suspData", "bodyRollAngleRear", np.pi / 180),
    "throttle": ("driverData", "throttle", 0.01), "brake": ("driverData", "brake", 0.01),
    "clutch": ("driverData", "clutch", 0.01), "rpm": ("driverData", "engineSpeed", 1.0),
}


def lowpass(x, cutoff_hz):
    """Zero-delay low-pass filter, so channels stay aligned in time."""
    from scipy.signal import butter, filtfilt
    return filtfilt(*butter(2, cutoff_hz * 2 * DT), x)


def load(path):
    """Return a dict of equally long arrays. Gaps in the navigation data are cut out later
    by the "ok" channel (False where a signal was missing or the unit rated itself inaccurate)."""
    from scipy.io import loadmat
    raw = loadmat(path, squeeze_me=True, struct_as_record=False,
                  variable_names=["insData", "suspData", "driverData", "tireData", "insStatus"])
    t = np.asarray(raw["insData"].vxCG.time, float)
    log, ok = {"t": t}, np.ones(len(t), bool)
    for name, (group, channel, factor) in _CHANNELS.items():
        c = getattr(raw[group], channel)
        v, tv = np.asarray(c.value, float) * factor, np.asarray(c.time, float)
        good = np.isfinite(v)
        ok &= np.interp(t, tv, good.astype(float)) > 0.99
        v = np.interp(tv, tv[good], v[good])
        if len(v) > 5 * len(t):                       # 1000 Hz sensor: average, centred on each sample
            v = np.convolve(np.pad(v, 5, mode="edge"), np.r_[0.5, np.ones(9), 0.5] / 10, "same")[5:-5]
        log[name] = np.interp(t, tv, v)
    # The unit's own quality signals: navigation settled, heading known within 0.15 deg.
    # Sideslip is only as good as the heading.
    status = raw["insStatus"]
    heading_sd = np.asarray(status.orientAccuracy.heading, float)
    log["ok"] = ok & (np.asarray(status.navStatus.value) == 4) & (heading_sd > 0) & (heading_sd < 0.15)
    return log
