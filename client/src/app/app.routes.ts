import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/session';

export const routes: Routes = [
  { path: 'welcome', canActivate: [guestGuard], loadComponent: () => import('./pages/welcome').then(m => m.WelcomePage) },
  {
    path: '',
    canActivate: [authGuard],
    children: [
      { path: '', loadComponent: () => import('./pages/home').then(m => m.HomePage) },
      { path: 'exercise/:templateId', loadComponent: () => import('./pages/exercise').then(m => m.ExercisePage) },
      { path: 'review', loadComponent: () => import('./pages/review').then(m => m.ReviewPage) },
      { path: 'converter', loadComponent: () => import('./pages/converter').then(m => m.ConverterPage) },
      { path: 'machines', loadComponent: () => import('./pages/machines').then(m => m.MachinesPage) },
      { path: 'settings', loadComponent: () => import('./pages/settings').then(m => m.SettingsPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
