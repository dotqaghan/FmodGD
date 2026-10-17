package org.godotengine.godot.plugin.fmodgd;

import android.app.Activity;
import android.util.Log;
import android.view.View;
import org.godotengine.godot.Godot;
import org.godotengine.godot.plugin.GodotPlugin;

/**
 * Responsible for loading FMOD's native binaries and initializing FMOD's Java runtime for Android
 */
public class FmodGDPlugin extends GodotPlugin {
    private static final String TAG = "FmodGDPlugin";
    private static boolean isInitialized = false;

    public FmodGDPlugin(Godot godot) {
        super(godot);
    }

    @Override
    public String getPluginName() {
        return "FmodGD";
    }

    @Override
    public View onMainCreate(Activity activity) {
        if (!isInitialized) {
            try {
                Log.i(TAG, "Initializing FMOD native libraries and Java runtime...");

                try {
                    System.loadLibrary("fmodL");
                    System.loadLibrary("fmodstudioL");
                    Log.i(TAG, "Loaded FMOD debug libraries (libfmodL.so, libfmodstudioL.so)");
                } catch (UnsatisfiedLinkError e) {
                    System.loadLibrary("fmod");
                    System.loadLibrary("fmodstudio");
                    Log.i(TAG, "Loaded FMOD release libraries (libfmod.so, libfmodstudio.so)");
                }

                org.fmod.FMOD.init(activity);
                isInitialized = true;
                Log.i(TAG, "FMOD Java runtime successfully initialized.");
            } catch (Throwable t) {
                Log.e(TAG, "Failed to initialize FMOD Android Java runtime", t);
            }
        }
        return super.onMainCreate(activity);
    }

    @Override
    public void onMainDestroy() {
        if (isInitialized) {
            try {
                org.fmod.FMOD.close();
                isInitialized = false;
                Log.i(TAG, "FMOD Java runtime closed.");
            } catch (Throwable t) {
                Log.e(TAG, "Error during FMOD Java runtime shutdown", t);
            }
        }
        super.onMainDestroy();
    }
}
