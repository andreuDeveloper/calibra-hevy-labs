import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { lang } from './app/core/i18n';

document.documentElement.lang = lang;

bootstrapApplication(App, appConfig)
  .catch((err) => console.error(err));
