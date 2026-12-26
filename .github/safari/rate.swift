import CoreAudio
import Foundation
func addr(_ s: AudioObjectPropertySelector) -> AudioObjectPropertyAddress { .init(mSelector: s, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain) }
var a = addr(kAudioHardwarePropertyDefaultOutputDevice), dev = AudioDeviceID(0), n = UInt32(4)
AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &a, 0, nil, &n, &dev)
var r = Float64(CommandLine.arguments[1])!, b = addr(kAudioDevicePropertyNominalSampleRate)
print("rate", r, "status", AudioObjectSetPropertyData(dev, &b, 0, nil, 8, &r))
