# Getting Started with Create React App

This project was bootstrapped with [Create React App](https://github.com/facebook/create-react-app).

## Available Scripts

In the project directory, you can run:

### `yarn start`

Runs the app in the development mode.\
Open [http://localhost:3000](http://localhost:3000) to view it in the browser.

The page will reload if you make edits.\
You will also see any lint errors in the console.

### `yarn test`

Launches the test runner in the interactive watch mode.\
See the section about [running tests](https://facebook.github.io/create-react-app/docs/running-tests) for more information.

### `yarn build`

Builds the app for production to the `build` folder.\
It correctly bundles React in production mode and optimizes the build for the best performance.

The build is minified and the filenames include the hashes.\
Your app is ready to be deployed!

See the section about [deployment](https://facebook.github.io/create-react-app/docs/deployment) for more information.

### `yarn eject`

**Note: this is a one-way operation. Once you `eject`, you can’t go back!**

If you aren’t satisfied with the build tool and configuration choices, you can `eject` at any time. This command will remove the single build dependency from your project.

Instead, it will copy all the configuration files and the transitive dependencies (webpack, Babel, ESLint, etc) right into your project so you have full control over them. All of the commands except `eject` will still work, but they will point to the copied scripts so you can tweak them. At this point you’re on your own.

You don’t have to ever use `eject`. The curated feature set is suitable for small and middle deployments, and you shouldn’t feel obligated to use this feature. However we understand that this tool wouldn’t be useful if you couldn’t customize it when you are ready for it.

## Learn More

You can learn more in the [Create React App documentation](https://facebook.github.io/create-react-app/docs/getting-started).

To learn React, check out the [React documentation](https://reactjs.org/).

## StreamerSongList V2 overlay setup (for streamers)

Overlays that use the new StreamerSongList integration (`StreamerSongListContainerV2`) need a per-streamer access token appended to their overlay URL. Pointed at the production API (`https://api.streamersonglist.com`).

1. Log in at [streamersonglist.com](https://streamersonglist.com/) and go to **Settings > Access**.
2. Create a new **Streamer Access Token** (give it a name, e.g. your channel name) and set its expiration far in the future (e.g. the year 2050) so the overlay doesn't stop working unexpectedly. Copy the token.
3. Take the overlay URL you were given and append your Twitch username and token as query parameters:

   ```
   https://<overlay-url>?streamer=<your_twitch_username>&token=<your_streamer_access_token>
   ```

4. Paste that full URL into OBS as a Browser Source.

Keep this URL private — anyone with it has read access to your StreamerSongList queue/song data. If it ever leaks, revoke the token from Settings > Access and generate a new one.


## Seasonal themes (`theSongeryOriginalMusicRaven`)

The Raven overlay picks its theme from the date (local time, inclusive):

| Theme | `theme=` | Dates |
|---|---|---|
| Birthday | `bday` | Aug 20 – 31 |
| Valentine's | `valentines` | Feb 12 – 19 |
| Halloween | `halloween` | Sept 11 – Nov 1 |
| St Paddy's | `stpaddys` | Mar 2 – 18 |
| Xmas | `xmas` | Nov 28 – Jan 10 |
| Normal | `normal` | any other day |

The dates live in `src/components/TheSongeryOriginalMusicRaven/TheSongeryOriginalMusicRavenContainer.tsx`. If two ranges overlap, the theme listed first in the table wins.

To test a theme outside its dates, add `theme=<name>` to the overlay URL, next to `streamer` and `token`:

```
https://<overlay-url>?streamer=<your_twitch_username>&token=<your_streamer_access_token>&theme=xmas
```

Remove the parameter for streaming, otherwise the theme stays forced all year. An unknown value logs a warning in the console and falls back to the date.
