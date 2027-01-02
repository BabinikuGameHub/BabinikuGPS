package com.mapbox.android.unity;

import android.Manifest;
import android.content.Context;
import android.content.pm.PackageManager;
import android.location.GnssStatus;
import android.location.Location;
import android.location.LocationListener;
import android.location.LocationManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import android.widget.Toast;

public class AndroidGps {
    private static final String TAG = "Mapbox_Android_Unity_GPS";

    public static final int PROVIDER_BIT_NETWORK = 1;
    public static final int PROVIDER_BIT_GPS = 2;

    public static final int PRECISION_NONE = 0;
    public static final int PRECISION_COARSE = 1;
    public static final int PRECISION_PRECISE = 2;

    private final Object _lock = new Object();
    private boolean _isRunning;
    private Context _context;

    private static AndroidGps _instance;
    private static LocationListener _listenerNetwork;
    private static LocationListener _listenerGps;
    private static LocationManager _locationManager;
    private static GnssStatus.Callback _gnssStatusCallback;

    private int _registeredMask;
    private int _dirtyMask;
    private int _boundPrecisionMode;
    private long _bindingEpochNanos;
    private boolean _gnssRegistered;

    public Location lastKnownLocationNetwork;
    public Location lastKnownLocationGps;
    public boolean hasGpsFix;
    public int timeToFirstGpsFix;
    public int satellitesInView;
    public int satellitesUsedInFix;

    private AndroidGps(Context context) {
        Log.v(TAG, "constructor");
        _context = context;
        hasGpsFix = false;
        timeToFirstGpsFix = 0;
        satellitesInView = 0;
        satellitesUsedInFix = 0;
        ensureLocationManagerLocked();
    }

    public static AndroidGps instance(Context context) {
        Log.v(TAG, "instance()");
        if (_instance == null) {
            _instance = new AndroidGps(context);
        } else if (context != null) {
            synchronized (_instance._lock) {
                _instance._context = context;
                _instance.ensureLocationManagerLocked();
            }
        }
        return _instance;
    }

    public void showMessage(String message) {
        Log.v(TAG, "showMessage()");
        if (_context == null) {
            return;
        }
        Toast.makeText(_context, message, Toast.LENGTH_SHORT).show();
    }

    private void ensureLocationManagerLocked() {
        if (_locationManager == null && _context != null) {
            try {
                _locationManager = (LocationManager) _context.getSystemService(Context.LOCATION_SERVICE);
            } catch (RuntimeException ex) {
                Log.w(TAG, "location manager unavailable");
            }
        }
    }

    private boolean hasPermissionLocked(String permission) {
        if (_context == null) {
            return false;
        }
        if (Build.VERSION.SDK_INT < 23) {
            return true;
        }
        try {
            return _context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED;
        } catch (RuntimeException ex) {
            return false;
        }
    }

    private int getCurrentPrecisionModeLocked() {
        boolean hasFine = hasPermissionLocked(Manifest.permission.ACCESS_FINE_LOCATION);
        if (hasFine) {
            return PRECISION_PRECISE;
        }
        boolean hasCoarse = hasPermissionLocked(Manifest.permission.ACCESS_COARSE_LOCATION);
        if (hasCoarse) {
            return PRECISION_COARSE;
        }
        return PRECISION_NONE;
    }

    public boolean getIsNetworkEnabled() {
        synchronized (_lock) {
            ensureLocationManagerLocked();
            if (_locationManager == null) {
                return false;
            }
            try {
                return _locationManager.isProviderEnabled(LocationManager.NETWORK_PROVIDER);
            } catch (RuntimeException ex) {
                return false;
            }
        }
    }

    public boolean getIsGpsEnabled() {
        synchronized (_lock) {
            ensureLocationManagerLocked();
            if (_locationManager == null) {
                return false;
            }
            try {
                return _locationManager.isProviderEnabled(LocationManager.GPS_PROVIDER);
            } catch (RuntimeException ex) {
                return false;
            }
        }
    }

    public boolean getIsLocationServiceAvailable() {
        return getIsNetworkEnabled() || getIsGpsEnabled();
    }

    public long getBindingEpochNanos() {
        synchronized (_lock) {
            return _bindingEpochNanos;
        }
    }

    public boolean isGnssStatusRegistered() {
        synchronized (_lock) {
            return _gnssRegistered;
        }
    }

    public int getRegisteredProviderMask() {
        synchronized (_lock) {
            return _registeredMask;
        }
    }

    public int getBoundPrecisionMode() {
        synchronized (_lock) {
            return _boundPrecisionMode;
        }
    }

    public void startLocationListeners(float minDistance, long minTime) {
        Log.v(TAG, "startLocationListeners()");
        reconcileLocationListeners(0.0f, minTime);
    }

    public int reconcileLocationListeners(float minDistance, long minTime) {
        synchronized (_lock) {
            ensureLocationManagerLocked();
            if (_locationManager == null) {
                clearAllStateLocked(true);
                return 0;
            }

            int precisionMode = getCurrentPrecisionModeLocked();
            if (precisionMode == PRECISION_NONE) {
                Log.e(TAG, "no location permissions granted");
                clearAllStateLocked(true);
                return 0;
            }

            boolean networkEnabled = isProviderEnabledLocked(LocationManager.NETWORK_PROVIDER);
            boolean gpsEnabled = isProviderEnabledLocked(LocationManager.GPS_PROVIDER);
            if (!networkEnabled && !gpsEnabled) {
                Log.e(TAG, "location services not available");
                clearAllStateLocked(true);
                return 0;
            }

            int eligibleMask = 0;
            if (networkEnabled) {
                eligibleMask |= PROVIDER_BIT_NETWORK;
            }
            if (precisionMode == PRECISION_PRECISE && gpsEnabled) {
                eligibleMask |= PROVIDER_BIT_GPS;
            }

            if (eligibleMask == 0) {
                clearAllStateLocked(true);
                return 0;
            }

            boolean precisionChanged = precisionMode != _boundPrecisionMode;
            if (precisionChanged) {
                unregisterAllLocked();
                clearSlotsLocked();
                clearSatelliteStateLocked();
                _bindingEpochNanos = 0L;
                _boundPrecisionMode = precisionMode;
            } else {
                int toRemove = _registeredMask & ((~eligibleMask) | _dirtyMask);
                if ((toRemove & PROVIDER_BIT_NETWORK) != 0) {
                    unregisterNetworkLocked();
                    lastKnownLocationNetwork = null;
                    _dirtyMask &= ~PROVIDER_BIT_NETWORK;
                }
                if ((toRemove & PROVIDER_BIT_GPS) != 0) {
                    unregisterGpsLocked();
                    unregisterGnssLocked();
                    lastKnownLocationGps = null;
                    clearSatelliteStateLocked();
                    _dirtyMask &= ~PROVIDER_BIT_GPS;
                }
            }

            if ((eligibleMask & PROVIDER_BIT_NETWORK) == 0) {
                lastKnownLocationNetwork = null;
                _dirtyMask &= ~PROVIDER_BIT_NETWORK;
            }
            if ((eligibleMask & PROVIDER_BIT_GPS) == 0) {
                lastKnownLocationGps = null;
                unregisterGnssLocked();
                clearSatelliteStateLocked();
                _dirtyMask &= ~PROVIDER_BIT_GPS;
            }

            int toRegister = eligibleMask & (~_registeredMask);
            boolean openingNewEpoch = (_registeredMask == 0) || precisionChanged;
            long candidateEpoch = _bindingEpochNanos;
            boolean boundSomethingNew = false;

            if (openingNewEpoch) {
                clearSlotsLocked();
                candidateEpoch = SystemClock.elapsedRealtimeNanos();
            }

            Looper mainLooper = Looper.getMainLooper();
            Handler mainHandler = mainLooper != null ? new Handler(mainLooper) : null;

            if ((toRegister & PROVIDER_BIT_NETWORK) != 0) {
                if (registerNetworkLocked(minTime, mainLooper)) {
                    boundSomethingNew = true;
                    readLastKnownNetworkLocked();
                }
            }

            if ((toRegister & PROVIDER_BIT_GPS) != 0 && precisionMode == PRECISION_PRECISE) {
                if (registerGpsLocked(minTime, mainLooper)) {
                    boundSomethingNew = true;
                    readLastKnownGpsLocked();
                }
            }

            if (precisionMode == PRECISION_PRECISE && (_registeredMask & PROVIDER_BIT_GPS) != 0 && !_gnssRegistered) {
                registerGnssLocked(mainHandler);
            }

            if (_registeredMask == 0) {
                clearAllStateLocked(true);
                return 0;
            }

            _isRunning = true;
            _boundPrecisionMode = precisionMode;
            if (openingNewEpoch && boundSomethingNew) {
                _bindingEpochNanos = candidateEpoch;
                Log.i(TAG, "location listeners bound");
            } else if (_bindingEpochNanos <= 0L) {
                _bindingEpochNanos = candidateEpoch > 0L ? candidateEpoch : SystemClock.elapsedRealtimeNanos();
                Log.i(TAG, "location listeners bound");
            }

            return _registeredMask;
        }
    }

    private boolean isProviderEnabledLocked(String provider) {
        if (_locationManager == null) {
            return false;
        }
        try {
            return _locationManager.isProviderEnabled(provider);
        } catch (RuntimeException ex) {
            return false;
        }
    }

    private boolean registerNetworkLocked(long minTime, Looper mainLooper) {
        final LocationListener listener = new NetworkLocationListener();
        _listenerNetwork = listener;
        _dirtyMask &= ~PROVIDER_BIT_NETWORK;
        try {
            _locationManager.requestLocationUpdates(
                LocationManager.NETWORK_PROVIDER,
                minTime,
                0.0f,
                listener,
                mainLooper);
            _registeredMask |= PROVIDER_BIT_NETWORK;
            return true;
        } catch (RuntimeException ex) {
            if (_listenerNetwork == listener) {
                _listenerNetwork = null;
            }
            _registeredMask &= ~PROVIDER_BIT_NETWORK;
            Log.w(TAG, "network listener bind failed");
            return false;
        }
    }

    private boolean registerGpsLocked(long minTime, Looper mainLooper) {
        if (!hasPermissionLocked(Manifest.permission.ACCESS_FINE_LOCATION)) {
            return false;
        }
        final LocationListener listener = new GpsLocationListener();
        _listenerGps = listener;
        _dirtyMask &= ~PROVIDER_BIT_GPS;
        try {
            _locationManager.requestLocationUpdates(
                LocationManager.GPS_PROVIDER,
                minTime,
                0.0f,
                listener,
                mainLooper);
            _registeredMask |= PROVIDER_BIT_GPS;
            return true;
        } catch (RuntimeException ex) {
            if (_listenerGps == listener) {
                _listenerGps = null;
            }
            _registeredMask &= ~PROVIDER_BIT_GPS;
            Log.w(TAG, "gps listener bind failed");
            return false;
        }
    }

    private void registerGnssLocked(Handler mainHandler) {
        if (!hasPermissionLocked(Manifest.permission.ACCESS_FINE_LOCATION) || mainHandler == null) {
            _gnssRegistered = false;
            return;
        }
        final GnssStatus.Callback callback = new SatellitesCallback();
        _gnssStatusCallback = callback;
        try {
            boolean registered = _locationManager.registerGnssStatusCallback(callback, mainHandler);
            _gnssRegistered = registered;
            if (!registered && _gnssStatusCallback == callback) {
                _gnssStatusCallback = null;
            }
        } catch (RuntimeException ex) {
            if (_gnssStatusCallback == callback) {
                _gnssStatusCallback = null;
            }
            _gnssRegistered = false;
            Log.w(TAG, "gnss status registration failed");
        }
    }

    private void readLastKnownNetworkLocked() {
        try {
            Location cached = _locationManager.getLastKnownLocation(LocationManager.NETWORK_PROVIDER);
            if (cached != null) {
                lastKnownLocationNetwork = cached;
            }
        } catch (RuntimeException ex) {
            Log.w(TAG, "network cache read failed");
        }
    }

    private void readLastKnownGpsLocked() {
        if (!hasPermissionLocked(Manifest.permission.ACCESS_FINE_LOCATION)) {
            return;
        }
        try {
            Location cached = _locationManager.getLastKnownLocation(LocationManager.GPS_PROVIDER);
            if (cached != null) {
                lastKnownLocationGps = cached;
            }
        } catch (RuntimeException ex) {
            Log.w(TAG, "gps cache read failed");
        }
    }

    public void stopLocationListeners() {
        synchronized (_lock) {
            clearAllStateLocked(true);
        }
    }

    private void clearAllStateLocked(boolean unregister) {
        if (unregister) {
            unregisterAllLocked();
        }
        clearSlotsLocked();
        clearSatelliteStateLocked();
        _registeredMask = 0;
        _dirtyMask = 0;
        _boundPrecisionMode = PRECISION_NONE;
        _bindingEpochNanos = 0L;
        _isRunning = false;
    }

    private void unregisterAllLocked() {
        unregisterNetworkLocked();
        unregisterGpsLocked();
        unregisterGnssLocked();
    }

    private void unregisterNetworkLocked() {
        LocationListener listener = _listenerNetwork;
        _listenerNetwork = null;
        _registeredMask &= ~PROVIDER_BIT_NETWORK;
        if (listener != null && _locationManager != null) {
            try {
                _locationManager.removeUpdates(listener);
            } catch (RuntimeException ex) {
                Log.w(TAG, "network listener stop failed");
            }
        }
    }

    private void unregisterGpsLocked() {
        LocationListener listener = _listenerGps;
        _listenerGps = null;
        _registeredMask &= ~PROVIDER_BIT_GPS;
        if (listener != null && _locationManager != null) {
            try {
                _locationManager.removeUpdates(listener);
            } catch (RuntimeException ex) {
                Log.w(TAG, "gps listener stop failed");
            }
        }
    }

    private void unregisterGnssLocked() {
        GnssStatus.Callback callback = _gnssStatusCallback;
        _gnssStatusCallback = null;
        _gnssRegistered = false;
        if (callback != null && _locationManager != null) {
            try {
                _locationManager.unregisterGnssStatusCallback(callback);
            } catch (RuntimeException ex) {
                Log.w(TAG, "gnss status stop failed");
            }
        }
    }

    private void clearSlotsLocked() {
        lastKnownLocationNetwork = null;
        lastKnownLocationGps = null;
    }

    private void clearSatelliteStateLocked() {
        hasGpsFix = false;
        satellitesInView = 0;
        satellitesUsedInFix = 0;
    }

    @Override
    protected void finalize() {
        stopLocationListeners();
    }

    private final class NetworkLocationListener implements LocationListener {
        @Override
        public void onLocationChanged(Location location) {
            synchronized (_lock) {
                if (_listenerNetwork != this || (_dirtyMask & PROVIDER_BIT_NETWORK) != 0) {
                    return;
                }
                if (location != null) {
                    lastKnownLocationNetwork = location;
                }
            }
        }

        @Override
        public void onStatusChanged(String provider, int status, Bundle extras) {
        }

        @Override
        public void onProviderEnabled(String provider) {
            synchronized (_lock) {
                if (_listenerNetwork != this) {
                    return;
                }
                _dirtyMask |= PROVIDER_BIT_NETWORK;
                lastKnownLocationNetwork = null;
            }
        }

        @Override
        public void onProviderDisabled(String provider) {
            synchronized (_lock) {
                if (_listenerNetwork != this) {
                    return;
                }
                _dirtyMask |= PROVIDER_BIT_NETWORK;
                lastKnownLocationNetwork = null;
            }
        }
    }

    private final class GpsLocationListener implements LocationListener {
        @Override
        public void onLocationChanged(Location location) {
            synchronized (_lock) {
                if (_listenerGps != this || (_dirtyMask & PROVIDER_BIT_GPS) != 0) {
                    return;
                }
                if (location != null) {
                    lastKnownLocationGps = location;
                }
            }
        }

        @Override
        public void onStatusChanged(String provider, int status, Bundle extras) {
            if (status == 0 || status == 1) {
                synchronized (_lock) {
                    if (_listenerGps != this) {
                        return;
                    }
                    hasGpsFix = false;
                }
            }
        }

        @Override
        public void onProviderEnabled(String provider) {
            synchronized (_lock) {
                if (_listenerGps != this) {
                    return;
                }
                _dirtyMask |= PROVIDER_BIT_GPS;
                lastKnownLocationGps = null;
                clearSatelliteStateLocked();
            }
        }

        @Override
        public void onProviderDisabled(String provider) {
            synchronized (_lock) {
                if (_listenerGps != this) {
                    return;
                }
                _dirtyMask |= PROVIDER_BIT_GPS;
                lastKnownLocationGps = null;
                clearSatelliteStateLocked();
            }
        }
    }

    private final class SatellitesCallback extends GnssStatus.Callback {
        @Override
        public void onFirstFix(int ttffMillis) {
            synchronized (_lock) {
                if (_gnssStatusCallback != this) {
                    return;
                }
                timeToFirstGpsFix = ttffMillis;
            }
            Log.i(TAG, String.format("time to first fix %d sec", ttffMillis / 1000));
        }

        @Override
        public void onSatelliteStatusChanged(GnssStatus status) {
            super.onSatelliteStatusChanged(status);
            if (status == null) {
                return;
            }
            int count = status.getSatelliteCount();
            int usedInFix = 0;
            for (int i = 0; i < count; i++) {
                if (status.usedInFix(i)) {
                    usedInFix++;
                }
            }
            synchronized (_lock) {
                if (_gnssStatusCallback != this) {
                    return;
                }
                satellitesInView = count;
                satellitesUsedInFix = usedInFix;
                hasGpsFix = usedInFix != 0;
            }
        }
    }
}
