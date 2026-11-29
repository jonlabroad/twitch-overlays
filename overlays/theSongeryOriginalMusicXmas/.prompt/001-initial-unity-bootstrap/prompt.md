# Bootstrap Unity Overlay Project

## Description

Bootstrap the initial project that will allow me to add overlay effects that are added to the (existing) animated logo (png sequence).

There exists a (mostly manually created) Unity project that handles St Paddy's Day coin dropping animations. Use that as a rough guide to clarify what I'm trying to do. It is by no means a perfect project, it was slapped together to create one overlay animation. I want this to be more general and solid so it can be used more in the future. I want the end-to-end workflow to be fairly "automated" and consistent, without too much manual operation and resizing/scaling/reposition of components.

Use the same aspect ratio as the St Paddy's day one, and the input logo. The end result needs to be sized exactly the same as the existing one, since these overlays replace one another based on the time of year.

## Outputs
* Unity Project that includes the base overlay. It animates within Unity (not rendered there though), so that it can be used as a solid guide to refine the animations.
* The animations should be layered in a way such that they can be composed together w/ the base overlay in an app like. Ex. a "snow" effect may have a background and foreground layers.
* Output layers are rendered png sequences. If a movie can also be exported alongside it, that would be great too.
* Add a very very basic example overlay animation within Unity, so I can test it out and see if it all conforms to my requirements.

## References
* Overall project description - `overlays\theSongeryOriginalMusicXmas\.prompt\project-description.md`
* St Paddy's Day version - `D:\Cloud\Dropbox\General\art\TheSongery\overlays\OriginalMusic\OriginalMusicRavenStPaddys`
* Static Logo (the freeze frame) - `overlays\baseRavenAnimation\static-reference.png`
* Animated logo frames - `overlays\baseRavenAnimation\images`