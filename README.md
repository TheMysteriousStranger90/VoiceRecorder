# AzioVoice Recorder

![Screens1](Screenshots/Screen1.png)
![Screens2](Screenshots/Screen2.png)
![Screens3](Screenshots/Screen3.png)
![Screens4](Screenshots/Screen4.png)
![Screens5](Screenshots/Screen5.png)
![Screens6](Screenshots/Screen6.png)
![Screens7](Screenshots/Screen7.png)
![Screens8](Screenshots/Screen8.png)
![Screens9](Screenshots/Screen9.png)

## Description

AzioVoice Recorder is a modern application for Windows that provides audio recording capabilities with advanced audio filtering. Built with Avalonia UI and CSCore, it offers an intuitive interface for capturing high-quality audio recordings.

### Core Functionality
* **Multi-Device Support:** Record from any available audio input device
* **High-Quality Recording:** WAV format output with configurable audio settings
* **File Management:** Browse, play, and delete recordings with metadata display
* **Customizable Settings:** Configure sample rate, bit depth, and channel count

### Audio Filters
Choose from over 20 professional-grade audio filters and effects:

**Reverb Effects:**
* **Small Room:** Intimate room acoustics for natural sound
* **Large Hall:** Spacious concert hall ambiance
* **Cathedral:** Church-like acoustics with very long decay

**Echo Effects:**
* **Subtle Echo:** Slight repetition for depth
* **Slapback Echo:** Rockabilly-style quick echo
* **Long Echo:** Spacey, extended delay effect

**Chorus Effects:**
* **Rich Chorus:** Thick, lush layered sound
* **Subtle Chorus:** Light vocal enhancement

**Flanger Effects:**
* **Jet Flanger:** Classic sweeping, whooshing sound
* **Gentle Flanger:** Subtle movement and texture

**Distortion Effects:**
* **Warm Distortion:** Adds analog warmth and character
* **Heavy Distortion:** Aggressive edge and saturation

**Compressor Effects:**
* **Voice Compressor:** Optimized for vocals and podcasts
* **Gentle Compression:** Subtle dynamic leveling
* **Broadcast Compressor:** Professional radio broadcast style

**Special Effects:**
* **Robot Voice:** Robotic modulation effect
* **Tremolo:** Classic amplitude modulation

**Effect Chains (Combined Effects):**
* **Professional Vocal:** Compression + subtle reverb for polished recordings
* **Atmospheric:** Chorus + reverb + echo for ethereal soundscapes
* **Vintage Radio:** Warm distortion + compression for retro broadcast sound

* **None:** Pure, unprocessed audio capture

### User Interface
* **Dual Theme Support:** Switch between Main (dark) and Second (light) themes
* **Persistent Theme Settings:** Your theme preference is automatically saved
* **Status Bar:** Clear feedback for all operations
* **Intuitive Navigation:** Quick access to Recording, Files, and Settings

### File Explorer
* **Detailed File Information:** Name, duration, size, date, and location
* **Quick Actions:** Play, delete, and open files with system default apps
* **Organized Storage:** Automatic folder structure in `Documents/AzioVoiceRecorder`

### Settings
* **Audio Format Configuration:**
    - Sample Rate: 8-192 kHz (default: 44.1 kHz CD quality)
    - Bit Depth: 8, 16, 24, or 32 bits (default: 16-bit)
    - Channels: Mono or Stereo (default: Stereo)
* **Theme Selection:** Toggle between main and second themes with instant preview
* **Persistent Storage:** Settings are saved to `%APPDATA%\AzioVoiceRecorder\settings.json`


## System Requirements
* **Operating System:** Windows 11 (x64)
* **Runtime:** none required — the app ships as a self-contained .NET 10 build
* **Memory:** 2GB RAM minimum
* **Storage:** 100MB available space
* **Audio:** Compatible audio input device (microphone)
* **Permissions:** Microphone access (configure in Windows Privacy Settings)

## Usage

### Recording Audio
1. Select the device you want to record from the list
2. Choose from available filters to enhance your audio OR select "Without Filters" if you don't want to use any filters
3. Click the "Start Recording" button to begin recording
4. Click the "Stop Recording" button to stop recording - the file will be saved automatically
5. Monitor recording status in the status bar at the bottom

### Browsing Files
1. Click the Files icon to view all your recordings
2. Use playback controls to listen to recordings
3. Delete unwanted files
4. View detailed metadata for each recording

### Managing Settings
1. Click the Settings icon in the navigation panel
2. Adjust audio format settings (sample rate, bit depth, channels) as needed
3. Toggle between light and dark themes using the switch
4. Click "Save Settings" to apply changes to future recordings
5. Use "Reset to Default" to restore factory settings

## Contributing

Pull requests are welcome. For major changes, please open an issue first to discuss what you would like to change.

## Author

Bohdan Harabadzhyu

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Microsoft Store

[![Get it from Microsoft Store](https://get.microsoft.com/images/en-us%20dark.svg)](https://apps.microsoft.com/detail/9PP795T0KSFP)

## SourceForge

[![Download VoiceRecorder](https://a.fsdn.com/con/app/sf-download-button)](https://sourceforge.net/projects/voice-recorder-stranger90/files/latest/download)

## YouTube Review
<details>
<summary>📺 Watch Video Review</summary>

[![YouTube](http://i.ytimg.com/vi/yOA-aRZ6elw/hqdefault.jpg)](https://www.youtube.com/watch?v=yOA-aRZ6elw)
</details>
